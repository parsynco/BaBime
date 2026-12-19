using InsuHub.Application.Identity;
using InsuHub.Application.Notifications;
using InsuHub.Application.Orders;
using InsuHub.Domain.Orders;
using InsuHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace InsuHub.Infrastructure.Orders;

public sealed class PriceProposalService(InsuHubDbContext db, TimeProvider timeProvider, IInAppNotificationService inAppNotifications, IOrderStore orders) : IPriceProposalService
{
    public async Task<PriceProposal> CreateAsync(string tenantCode, string orderId, long amount, string reason, Guid? userId, string? role, CancellationToken cancellationToken = default)
    {
        var proposal = new PriceProposal
        {
            TenantCode = tenantCode,
            OrderId = orderId,
            Amount = amount,
            Reason = reason,
            CreatedByUserId = userId,
            CreatedByRole = role,
            CreatedAt = timeProvider.GetUtcNow(),
        };
        db.PriceProposals.Add(proposal);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        // notify customer (best-effort)
        try
        {
            var order = await orders.FindAsync(tenantCode, orderId, cancellationToken).ConfigureAwait(false);
            if (order is not null)
            {
                await inAppNotifications.PublishAsync(tenantCode, order.CustomerId, NotificationOwnerTypes.Customer, "قیمت جدید پیشنهاد شد", $"برای سفارش {orderId} قیمت جدید {amount:N0} ریال پیشنهاد شد.", $"/app/orders", cancellationToken);
            }
        }
        catch { }

        return proposal;
    }

    public Task<PriceProposal?> GetAsync(string tenantCode, Guid id, CancellationToken cancellationToken = default)
        => db.PriceProposals.AsNoTracking().FirstOrDefaultAsync(p => p.TenantCode == tenantCode && p.Id == id, cancellationToken);

    public async Task<IReadOnlyList<PriceProposal>> ListForOrderAsync(string tenantCode, string orderId, CancellationToken cancellationToken = default)
        => await db.PriceProposals.AsNoTracking().Where(p => p.TenantCode == tenantCode && p.OrderId == orderId).OrderByDescending(p => p.CreatedAt).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<bool> AcceptAsync(string tenantCode, Guid id, CancellationToken cancellationToken = default)
    {
        var p = await db.PriceProposals.FirstOrDefaultAsync(x => x.TenantCode == tenantCode && x.Id == id, cancellationToken).ConfigureAwait(false);
        if (p is null || p.Status != "pending") return false;
        p.Status = "accepted";
        p.ResolvedAt = timeProvider.GetUtcNow();
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<bool> RejectAsync(string tenantCode, Guid id, CancellationToken cancellationToken = default)
    {
        var p = await db.PriceProposals.FirstOrDefaultAsync(x => x.TenantCode == tenantCode && x.Id == id, cancellationToken).ConfigureAwait(false);
        if (p is null || p.Status != "pending") return false;
        p.Status = "rejected";
        p.ResolvedAt = timeProvider.GetUtcNow();
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }
}

public sealed partial class PaymentLinkService(
    InsuHubDbContext db,
    TimeProvider timeProvider,
    ISmsSender smsSender,
    ICustomerProfileDirectory profiles,
    IOrderStore orders,
    IInAppNotificationService inAppNotifications,
    ILogger<PaymentLinkService> logger) : IPaymentLinkService
{
    [LoggerMessage(EventId = 7101, Level = LogLevel.Warning, Message = "Failed to send payment link SMS for order {OrderId}.")]
    private static partial void LogSmsFailed(ILogger logger, Exception exception, string orderId);

    public async Task<PaymentLink> CreateAsync(string tenantCode, string orderId, long amount, Guid reasonId, Guid? proposalId, Guid? userId, string? role, int expirySeconds, CancellationToken cancellationToken = default)
    {
        var plainToken = Guid.NewGuid().ToString("N");
        var link = new PaymentLink
        {
            TenantCode = tenantCode,
            OrderId = orderId,
            Amount = amount,
            ReasonId = reasonId,
            ProposalId = proposalId,
            TokenHash = HashToken(plainToken),
            Token = plainToken,
            Status = "active",
            ExpiresAt = timeProvider.GetUtcNow().AddSeconds(expirySeconds <= 0 ? 3600 : expirySeconds),
            CreatedByUserId = userId,
            CreatedByRole = role,
            CreatedAt = timeProvider.GetUtcNow(),
        };
        db.PaymentLinks.Add(link);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        // Send SMS with pay link (best-effort)
        try
        {
            var order = await orders.FindAsync(tenantCode, orderId, cancellationToken).ConfigureAwait(false);
            if (order is not null)
            {
                var customer = await profiles.FindAsync(tenantCode, order.CustomerId, cancellationToken).ConfigureAwait(false);
                if (customer is not null && !string.IsNullOrWhiteSpace(customer.PhoneNumber))
                {
                    var message = $"پرداخت سفارش {orderId}: /app/pay?token={link.Token}";
                    await smsSender.SendAsync(customer.PhoneNumber, message, cancellationToken).ConfigureAwait(false);
                }
                await inAppNotifications.PublishAsync(tenantCode, order.CustomerId, NotificationOwnerTypes.Customer, "لینک پرداخت ارسال شد", $"لینک پرداخت برای سفارش {orderId} ارسال شد.", $"/app/pay?token={link.Token}", cancellationToken);
            }
        }
        catch (Exception ex)
        {
            LogSmsFailed(logger, ex, orderId);
        }

        return link;
    }

    public Task<PaymentLink?> GetByTokenHashAsync(string tenantCode, string tokenHash, CancellationToken cancellationToken = default)
        => db.PaymentLinks.AsNoTracking().FirstOrDefaultAsync(l => l.TenantCode == tenantCode && l.TokenHash == HashToken(tokenHash), cancellationToken);

    public async Task<IReadOnlyList<PaymentLink>> ListForOrderAsync(string tenantCode, string orderId, CancellationToken cancellationToken = default)
        => await db.PaymentLinks.AsNoTracking().Where(l => l.TenantCode == tenantCode && l.OrderId == orderId).OrderByDescending(l => l.CreatedAt).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<bool> MarkPaidAsync(string tenantCode, Guid id, CancellationToken cancellationToken = default)
    {
        var link = await db.PaymentLinks.FirstOrDefaultAsync(l => l.TenantCode == tenantCode && l.Id == id, cancellationToken).ConfigureAwait(false);
        if (link is null || link.Status != "active") return false;
        link.Status = "paid";
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    private static string HashToken(string token)
    {
        var bytes = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token ?? string.Empty));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    public async Task<int> ResendAsync(string tenantCode, Guid id, int maxResend, int expirySeconds, CancellationToken cancellationToken = default)
    {
        var link = await db.PaymentLinks.FirstOrDefaultAsync(l => l.TenantCode == tenantCode && l.Id == id, cancellationToken).ConfigureAwait(false);
        if (link is null || link.Status != "active") return -1;
        if (link.ResendCount >= maxResend) return -2;
        var newPlain = Guid.NewGuid().ToString("N");
        link.ResendCount++;
        link.TokenHash = HashToken(newPlain);
        link.Token = newPlain;
        link.ExpiresAt = timeProvider.GetUtcNow().AddSeconds(expirySeconds <= 0 ? 3600 : expirySeconds);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        // SMS best-effort
        try
        {
            var order = await orders.FindAsync(tenantCode, link.OrderId, cancellationToken).ConfigureAwait(false);
            if (order is not null)
            {
                var customer = await profiles.FindAsync(tenantCode, order.CustomerId, cancellationToken).ConfigureAwait(false);
                if (customer is not null && !string.IsNullOrWhiteSpace(customer.PhoneNumber))
                {
                    var message = $"پرداخت سفارش {link.OrderId}: /app/pay?token={newPlain}";
                    await smsSender.SendAsync(customer.PhoneNumber, message, cancellationToken).ConfigureAwait(false);
                }
            }
        }
        catch (Exception ex)
        {
            LogSmsFailed(logger, ex, link.OrderId);
        }

        return link.ResendCount;
    }
}
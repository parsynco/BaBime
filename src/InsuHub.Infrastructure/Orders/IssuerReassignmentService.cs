using InsuHub.Application.Notifications;
using InsuHub.Application.Orders;
using InsuHub.Domain.Identity;
using InsuHub.Domain.Orders;
using InsuHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuHub.Infrastructure.Orders;

public sealed class IssuerReassignmentService(InsuHubDbContext db, IOrderStore orders, IInAppNotificationService inAppNotifications, TimeProvider timeProvider) : IIssuerReassignmentService
{
    public async Task<IssuerReassignmentResult> ReassignAsync(
        string tenantCode,
        string orderId,
        Guid newIssuerId,
        string allowedStatusesConfig,
        string reason,
        string? comment,
        Guid actorId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(reason)) return IssuerReassignmentResult.Fail("REASON_REQUIRED", "دلیل الزامی است.");
        if (string.IsNullOrWhiteSpace(comment)) return IssuerReassignmentResult.Fail("COMMENT_REQUIRED", "توضیح الزامی است.");

        var order = await orders.FindAsync(tenantCode, orderId, cancellationToken).ConfigureAwait(false);
        if (order is null) return IssuerReassignmentResult.Fail("ORDER_NOT_FOUND", "سفارش یافت نشد.");
        if (order.IsCompleted || order.StatusCode is "issued" or "cancelled")
            return IssuerReassignmentResult.Fail("ORDER_COMPLETED", "سفارش تکمیل شده است.");

        var allowed = (allowedStatusesConfig ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (allowed.Length > 0 && !allowed.Contains(order.StatusCode, StringComparer.Ordinal))
            return IssuerReassignmentResult.Fail("STATUS_NOT_ALLOWED", "وضعیت فعلی اجازه تغییر صدورگر را نمی‌دهد.");

        var membership = await db.IssuerMemberships.AsNoTracking()
            .FirstOrDefaultAsync(m => m.TenantCode == tenantCode && m.UserId == newIssuerId && m.Status == IssuerMembershipStatus.Active, cancellationToken)
            .ConfigureAwait(false);
        if (membership is null)
            return IssuerReassignmentResult.Fail("ISSUER_NOT_IN_TENANT", "صدورگر در این شرکت فعال نیست.");

        var fromIssuer = order.IssuerId;
        order.SetIssuerId(newIssuerId);
        order.SetStatusCode("reassigned_issuer");

        db.OrderTransitions.Add(new OrderTransition
        {
            OrderId = order.Id,
            TenantCode = tenantCode,
            FromStatus = order.StatusCode,
            ToStatus = "reassigned_issuer",
            ByUserId = actorId,
            ByRole = "tenant_admin",
            Type = "reassign_issuer",
            ReasonCode = reason,
            Comment = comment,
            FromIssuerId = fromIssuer,
            ToIssuerId = newIssuerId,
            At = timeProvider.GetUtcNow(),
        });

        await orders.SaveAsync(order, cancellationToken).ConfigureAwait(false);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            if (fromIssuer.HasValue)
                await inAppNotifications.PublishAsync(tenantCode, fromIssuer.Value, NotificationOwnerTypes.Staff, "صدورگر تغییر یافت", $"صدورگر سفارش {orderId} تغییر یافت.", null, cancellationToken);
            await inAppNotifications.PublishAsync(tenantCode, newIssuerId, NotificationOwnerTypes.Staff, "پرونده جدید به شما ارجاع شد", $"سفارش {orderId} به شما ارجاع شد.", null, cancellationToken);
        }
        catch { }

        return IssuerReassignmentResult.Ok();
    }
}
using InsuHub.Application.Notifications;
using InsuHub.Application.Orders;
using InsuHub.Domain.Orders;
using InsuHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuHub.Infrastructure.Orders;

public sealed class AccountantQueueService(IPaymentStore payments, IOrderStore orders, IOrderWorkflowService workflow, IInAppNotificationService inAppNotifications, TimeProvider timeProvider) : IAccountantQueueService
{
    public async Task<IReadOnlyList<AccountantQueueItem>> ListPendingAsync(string tenantCode, CancellationToken cancellationToken = default)
    {
        var all = await payments.ListForTenantAsync(tenantCode, cancellationToken).ConfigureAwait(false);
        return all
            .Where(p => p.Method == PaymentMethod.Offline && p.Status is PaymentStatus.Initiated or PaymentStatus.Redirected)
            .Select(p => new AccountantQueueItem(
                p.Id,
                p.OrderId,
                p.Amount,
                p.Leg,
                p.Status,
                p.CreatedAt,
                p.TrackingCode,
                p.SourceOwnerType,
                p.SourceCardNumber,
                p.SourceAccountNumber,
                p.SourceBankName,
                p.SellerId,
                p.SellerNameSnapshot,
                p.SellerPhoneSnapshot,
                p.SellerEmailSnapshot,
                p.ReceiptFileUrl,
                p.RejectReason))
            .OrderBy(p => p.CreatedAt)
            .ToList();
    }

    public async Task<bool> ApproveAsync(string tenantCode, Guid paymentId, Guid accountantId, CancellationToken cancellationToken = default)
    {
        var payment = await payments.FindAsync(tenantCode, paymentId, cancellationToken).ConfigureAwait(false);
        if (payment is null || payment.Method != PaymentMethod.Offline) return false;
        if (payment.Status is not (PaymentStatus.Initiated or PaymentStatus.Redirected)) return false;

        var now = timeProvider.GetUtcNow();
        payment.MarkAccountantVerified(accountantId, now);
        if (payment.Status == PaymentStatus.Redirected || payment.Status == PaymentStatus.Initiated)
        {
            // treat accountant approval as verification for offline leg
            try { payment.MarkVerified($"OFFLINE-{paymentId}", payment.Amount, now); } catch { /* already */ }
        }
        await payments.SaveAsync(payment, cancellationToken).ConfigureAwait(false);

        // move order to in_review
        try
        {
            var order = await orders.FindAsync(tenantCode, payment.OrderId, cancellationToken).ConfigureAwait(false);
            if (order is not null)
            {
                await workflow.EnsureSeededAsync(tenantCode, cancellationToken).ConfigureAwait(false);
                await workflow.TransitionAsync(order, "in_review", new WorkflowTransitionContext(tenantCode, order.Id, accountantId, "tenant_finance"), cancellationToken).ConfigureAwait(false);
                await orders.SaveAsync(order, cancellationToken).ConfigureAwait(false);
                if (order.SellerId.HasValue)
                    await inAppNotifications.PublishAsync(tenantCode, order.SellerId.Value, NotificationOwnerTypes.Staff, "پرداخت تأیید شد", $"پرداخت سفارش {payment.OrderId} تأیید شد.", null, cancellationToken);
            }
        }
        catch { }
        return true;
    }

    public async Task<bool> RejectAsync(string tenantCode, Guid paymentId, Guid accountantId, string reason, CancellationToken cancellationToken = default)
    {
        var payment = await payments.FindAsync(tenantCode, paymentId, cancellationToken).ConfigureAwait(false);
        if (payment is null || payment.Method != PaymentMethod.Offline) return false;
        payment.SetRejectReason(reason);
        payment.MarkFailed(string.IsNullOrWhiteSpace(reason) ? "REJECTED_BY_ACCOUNTANT" : reason);
        await payments.SaveAsync(payment, cancellationToken).ConfigureAwait(false);

        // move order to returned_to_seller
        try
        {
            var order = await orders.FindAsync(tenantCode, payment.OrderId, cancellationToken).ConfigureAwait(false);
            if (order is not null)
            {
                await workflow.EnsureSeededAsync(tenantCode, cancellationToken).ConfigureAwait(false);
                await workflow.TransitionAsync(order, "returned_to_seller", new WorkflowTransitionContext(tenantCode, order.Id, accountantId, "tenant_finance", reason, reason), cancellationToken).ConfigureAwait(false);
                await orders.SaveAsync(order, cancellationToken).ConfigureAwait(false);
                if (order.SellerId.HasValue)
                    await inAppNotifications.PublishAsync(tenantCode, order.SellerId.Value, NotificationOwnerTypes.Staff, "پرداخت رد شد", $"پرداخت سفارش {payment.OrderId} رد شد: {reason}", null, cancellationToken);
            }
        }
        catch { }
        return true;
    }
}
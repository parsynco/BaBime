using Babimeh.Application.DiscountTransfers;
using Babimeh.Application.Notifications;

namespace Babimeh.Infrastructure.DiscountTransfers;

/// <summary>
/// FR-NOTIF-001: discount-transfer state changes reach the customer in-app, by SMS and by email
/// through the durable outbox. The in-memory demo host logs instead (see MockDocumentServices).
/// </summary>
public sealed class CustomerDiscountTransferNotifier(ICustomerNotificationService notifications)
    : IDiscountTransferNotifier
{
    public Task NotifyAsync(
        DiscountTransferNotification notification,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(notification);

        var title = notification.Type switch
        {
            "discount_transfer.approved" => "انتقال تخفیف تأیید شد",
            "discount_transfer.rejected" => "انتقال تخفیف رد شد",
            "discount_transfer.expired" => "مهلت انتقال تخفیف پایان یافت",
            "discount_transfer.pending_review" => "مدارک انتقال تخفیف دریافت شد",
            "discount_transfer.documents_requested" => "مدرک بیشتری لازم است",
            _ => "به‌روزرسانی انتقال تخفیف",
        };

        return notifications.NotifyAsync(
            new CustomerNotification(
                notification.TenantCode,
                notification.CustomerId,
                title,
                notification.Message),
            cancellationToken);
    }
}

namespace Babimeh.Application.Notifications;

/// <summary>
/// Transactional customer notification delivered in-app and, when contact details exist, by SMS
/// and email (FR-NOTIF-001..003). Delivery goes through the durable outbox.
/// </summary>
public sealed record CustomerNotification(
    string TenantCode,
    Guid CustomerId,
    string Title,
    string Body,
    string? Url = null,
    string? EmailSubject = null);

public interface ICustomerNotificationService
{
    Task NotifyAsync(CustomerNotification notification, CancellationToken cancellationToken = default);
}

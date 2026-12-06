using System.Net;
using InsuHub.Application.Identity;
using InsuHub.Application.Notifications;

namespace InsuHub.Infrastructure.Notifications;

public sealed class CustomerNotificationService(
    ICustomerProfileDirectory customers,
    IInAppNotificationService inApp,
    IOutboxStore outbox,
    INotificationPreferenceStore preferences,
    EmailOptions email) : ICustomerNotificationService
{
    public async Task NotifyAsync(
        CustomerNotification notification,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(notification);

        var preference = await preferences
            .FindAsync(notification.TenantCode, notification.CustomerId, NotificationOwnerTypes.Customer, cancellationToken)
            .ConfigureAwait(false);
        var smsEnabled = preference?.SmsEnabled ?? true;
        var emailEnabled = preference?.EmailEnabled ?? true;
        var inAppEnabled = preference?.InAppEnabled ?? true;

        if (inAppEnabled)
        {
            await inApp.PublishAsync(
                notification.TenantCode,
                notification.CustomerId,
                NotificationOwnerTypes.Customer,
                notification.Title,
                notification.Body,
                notification.Url,
                cancellationToken).ConfigureAwait(false);
        }

        var customer = await customers
            .FindAsync(notification.TenantCode, notification.CustomerId, cancellationToken)
            .ConfigureAwait(false);
        if (customer is null || !customer.IsActive)
        {
            return;
        }

        if (smsEnabled && PhoneNumbers.Normalize(customer.PhoneNumber) is { } phone)
        {
            await outbox.EnqueueAsync(
                notification.TenantCode,
                OutboxMessageKinds.Sms,
                phone,
                subject: null,
                body: $"{notification.Title}\n{notification.Body}",
                dueAt: null,
                cancellationToken).ConfigureAwait(false);
        }

        if (emailEnabled && !string.IsNullOrWhiteSpace(customer.Email))
        {
            var subject = notification.EmailSubject ?? notification.Title;
            var link = string.IsNullOrWhiteSpace(notification.Url)
                ? string.Empty
                : $"<p><a href=\"{WebUtility.HtmlEncode(Absolute(notification.Url))}\">مشاهده در پنل</a></p>";
            var html = $"""
                <div dir="rtl" style="font-family:'Rubik',Arial,sans-serif;line-height:1.9">
                  <h2>{WebUtility.HtmlEncode(notification.Title)}</h2>
                  <p>{WebUtility.HtmlEncode(notification.Body)}</p>
                  {link}
                </div>
                """;

            await outbox.EnqueueAsync(
                notification.TenantCode,
                OutboxMessageKinds.Email,
                customer.Email,
                subject,
                html,
                dueAt: null,
                cancellationToken).ConfigureAwait(false);
        }
    }

    private string Absolute(string url) =>
        url.StartsWith("http", StringComparison.OrdinalIgnoreCase)
            ? url
            : email.PublicBaseUrl.TrimEnd('/') + "/" + url.TrimStart('/');
}

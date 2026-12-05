namespace InsuHub.Application.Notifications;

public sealed record NotificationPreference(
    Guid OwnerId,
    string OwnerType,
    bool SmsEnabled,
    bool EmailEnabled,
    bool InAppEnabled,
    DateTimeOffset UpdatedAt);

public interface INotificationPreferenceStore
{
    Task<NotificationPreference?> FindAsync(string tenantCode, Guid ownerId, string ownerType, CancellationToken cancellationToken = default);
    Task UpsertAsync(string tenantCode, NotificationPreference preference, CancellationToken cancellationToken = default);
}

namespace Babimeh.Application.Notifications;

/// <summary>
/// In-app notification for customers (FR-NOTIF-003).
/// </summary>
public sealed record InAppNotification(
    Guid Id,
    string TenantCode,
    Guid OwnerId,
    string OwnerType,
    string Title,
    string Body,
    string? Url,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ReadAt)
{
    public bool IsRead => ReadAt is not null;
}

public interface IInAppNotificationService
{
    Task PublishAsync(
        string tenantCode,
        Guid ownerId,
        string ownerType,
        string title,
        string body,
        string? url = null,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<InAppNotification>> ListAsync(
        string tenantCode,
        Guid ownerId,
        string ownerType,
        bool unreadOnly = false,
        int take = 50,
        CancellationToken cancellationToken = default);

    Task<bool> MarkReadAsync(
        string tenantCode,
        Guid ownerId,
        string ownerType,
        Guid notificationId,
        CancellationToken cancellationToken = default);
}

public static class NotificationOwnerTypes
{
    public const string Customer = "customer";
    public const string Staff = "staff";
}

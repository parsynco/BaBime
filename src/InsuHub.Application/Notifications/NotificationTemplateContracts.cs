namespace InsuHub.Application.Notifications;

/// <summary>
/// FR-NOTIF-006: platform-managed notification template. Body and subject may contain
/// {{variable}} placeholders that are substituted at render/preview time.
/// </summary>
public sealed record NotificationTemplate(
    Guid Id,
    string Key,
    string Channel,
    string Subject,
    string Body,
    int Version,
    bool Active,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record NotificationTemplatePreview(string RenderedSubject, string RenderedBody, IReadOnlyList<string> Variables);

public interface INotificationTemplateStore
{
    Task<IReadOnlyList<NotificationTemplate>> ListAsync(bool includeInactive = false, CancellationToken cancellationToken = default);

    Task<NotificationTemplate?> FindAsync(string key, string channel, CancellationToken cancellationToken = default);

    Task<NotificationTemplate?> FindVersionAsync(string key, string channel, int version, CancellationToken cancellationToken = default);

    Task UpsertAsync(NotificationTemplate value, CancellationToken cancellationToken = default);
}

public interface INotificationTemplateService
{
    Task<IReadOnlyList<NotificationTemplate>> ListAsync(bool includeInactive = false, CancellationToken cancellationToken = default);

    /// <summary>Creates the next version when content changes; a no-op identical save bumps nothing.</summary>
    Task<NotificationTemplate> SaveAsync(
        string key,
        string channel,
        string subject,
        string body,
        bool active,
        CancellationToken cancellationToken = default);

    Task<NotificationTemplatePreview?> PreviewAsync(
        string key,
        string channel,
        IReadOnlyDictionary<string, string>? variables,
        CancellationToken cancellationToken = default);
}

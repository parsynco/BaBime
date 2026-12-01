namespace Babimeh.Application.Notifications;

/// <summary>Kinds of messages that can be queued in the outbox.</summary>
public static class OutboxMessageKinds
{
    public const string Sms = "sms";
    public const string Email = "email";
}

/// <summary>
/// A message waiting to be delivered by an external provider. Retries are driven by
/// <see cref="IOutboxStore.LeaseAsync"/> so a process restart never drops a notification.
/// </summary>
public sealed record OutboxMessage(
    Guid Id,
    string TenantCode,
    string Kind,
    string Recipient,
    string? Subject,
    string Body,
    int Attempts,
    DateTimeOffset NextAttemptAt);

public sealed record EmailMessage(
    string To,
    string Subject,
    string HtmlBody,
    string? PlainTextBody = null);

/// <summary>Transactional email transport (FR-POL-004, FR-NOTIF-*).</summary>
public interface IEmailSender
{
    Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default);
}

public interface IOutboxStore
{
    Task EnqueueAsync(
        string tenantCode,
        string kind,
        string recipient,
        string? subject,
        string body,
        DateTimeOffset? dueAt = null,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<OutboxMessage>> LeaseAsync(
        int max,
        TimeSpan lease,
        CancellationToken cancellationToken = default);

    Task CompleteAsync(Guid messageId, CancellationToken cancellationToken = default);

    Task FailAsync(Guid messageId, string failureMessage, CancellationToken cancellationToken = default);
}

public sealed class OutboxOptions
{
    public const string SectionName = "Outbox";

    public bool Enabled { get; set; } = true;

    public int PollIntervalSeconds { get; set; } = 15;

    public int MaxAttempts { get; set; } = 6;

    public int BatchSize { get; set; } = 20;
}

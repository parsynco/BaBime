using System.Collections.Concurrent;
using InsuHub.Application.Notifications;
using Microsoft.EntityFrameworkCore;

namespace InsuHub.Infrastructure.Persistence;

public sealed class OutboxRecord
{
    public Guid Id { get; set; }

    public string TenantCode { get; set; } = string.Empty;

    public string Kind { get; set; } = string.Empty;

    public string Recipient { get; set; } = string.Empty;

    public string? Subject { get; set; }

    public string Body { get; set; } = string.Empty;

    public string Status { get; set; } = OutboxStatuses.Pending;

    public int Attempts { get; set; }

    public DateTimeOffset NextAttemptAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public string? LastError { get; set; }
}

public static class OutboxStatuses
{
    public const string Pending = "pending";
    public const string Sending = "sending";
    public const string Sent = "sent";
    public const string Failed = "failed";
}

public sealed class OutboxRecordConfiguration : Microsoft.EntityFrameworkCore.IEntityTypeConfiguration<OutboxRecord>
{
    public void Configure(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<OutboxRecord> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("outbox_messages");
        builder.HasKey(message => message.Id);
        builder.Property(message => message.TenantCode).HasMaxLength(40);
        builder.Property(message => message.Kind).HasMaxLength(20);
        builder.Property(message => message.Status).HasMaxLength(20);
        builder.Property(message => message.Recipient).HasMaxLength(4096);
        builder.Property(message => message.Subject).HasMaxLength(4096);

        builder.HasIndex(message => new { message.Status, message.NextAttemptAt })
            .HasDatabaseName("ix_outbox_messages_due");
    }
}

/// <summary>Non-durable outbox used by the in-memory demo host; nothing is delivered.</summary>
public sealed class InMemoryOutboxStore(TimeProvider timeProvider) : IOutboxStore
{
    private readonly ConcurrentQueue<OutboxMessage> _messages = new();

    public Task EnqueueAsync(
        string tenantCode,
        string kind,
        string recipient,
        string? subject,
        string body,
        DateTimeOffset? dueAt = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(recipient);
        ArgumentException.ThrowIfNullOrWhiteSpace(body);

        _messages.Enqueue(new OutboxMessage(
            Guid.NewGuid(),
            tenantCode,
            kind,
            recipient,
            subject,
            body,
            0,
            dueAt ?? timeProvider.GetUtcNow()));
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<OutboxMessage>> LeaseAsync(
        int max,
        TimeSpan lease,
        CancellationToken cancellationToken = default)
    {
        var due = _messages
            .Where(message => message.NextAttemptAt <= timeProvider.GetUtcNow())
            .Take(Math.Clamp(max, 1, 200))
            .ToArray();
        return Task.FromResult<IReadOnlyList<OutboxMessage>>(due);
    }

    public Task CompleteAsync(Guid messageId, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task FailAsync(Guid messageId, string failureMessage, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;
}

public sealed class EfOutboxStore(
    IDbContextFactory<InsuHubDbContext> contextFactory,
    OutboxOptions options,
    TimeProvider timeProvider) : IOutboxStore
{
    public async Task EnqueueAsync(
        string tenantCode,
        string kind,
        string recipient,
        string? subject,
        string body,
        DateTimeOffset? dueAt = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(recipient);
        ArgumentException.ThrowIfNullOrWhiteSpace(body);

        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var now = timeProvider.GetUtcNow();
        db.OutboxMessages.Add(new OutboxRecord
        {
            Id = Guid.NewGuid(),
            TenantCode = tenantCode,
            Kind = kind,
            Recipient = recipient,
            Subject = subject,
            Body = body,
            Status = OutboxStatuses.Pending,
            NextAttemptAt = dueAt ?? now,
            CreatedAt = now,
            UpdatedAt = now,
        });

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<OutboxMessage>> LeaseAsync(
        int max,
        TimeSpan lease,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var now = timeProvider.GetUtcNow();

        var candidates = (await db.OutboxMessages
            .AsNoTracking()
            .Where(message => message.Status == OutboxStatuses.Pending && message.NextAttemptAt <= now)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false))
            .OrderBy(message => message.NextAttemptAt)
            .Take(Math.Clamp(max, 1, 200))
            .ToList();

        var leased = new List<OutboxMessage>(candidates.Count);
        foreach (var candidate in candidates)
        {
            var claimed = await db.OutboxMessages
                .Where(message => message.Id == candidate.Id && message.Status == OutboxStatuses.Pending)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(message => message.Status, OutboxStatuses.Sending)
                        .SetProperty(message => message.UpdatedAt, now),
                    cancellationToken)
                .ConfigureAwait(false);

            if (claimed == 1)
            {
                leased.Add(new OutboxMessage(
                    candidate.Id,
                    candidate.TenantCode,
                    candidate.Kind,
                    candidate.Recipient,
                    candidate.Subject,
                    candidate.Body,
                    candidate.Attempts,
                    candidate.NextAttemptAt));
            }
        }

        var staleBefore = now - lease;
        await db.OutboxMessages
            .Where(message => message.Status == OutboxStatuses.Sending && message.UpdatedAt <= staleBefore)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(message => message.Status, OutboxStatuses.Pending)
                    .SetProperty(message => message.NextAttemptAt, now),
                cancellationToken)
            .ConfigureAwait(false);

        return leased;
    }

    public async Task CompleteAsync(Guid messageId, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await db.OutboxMessages
            .Where(message => message.Id == messageId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(message => message.Status, OutboxStatuses.Sent)
                    .SetProperty(message => message.UpdatedAt, timeProvider.GetUtcNow())
                    .SetProperty(message => message.LastError, (string?)null),
                cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task FailAsync(Guid messageId, string failureMessage, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var message = await db.OutboxMessages
            .FirstOrDefaultAsync(candidate => candidate.Id == messageId, cancellationToken)
            .ConfigureAwait(false);

        if (message is null)
        {
            return;
        }

        var now = timeProvider.GetUtcNow();
        message.Attempts++;
        message.LastError = failureMessage.Length > 1000 ? failureMessage[..1000] : failureMessage;
        message.UpdatedAt = now;

        if (message.Attempts >= options.MaxAttempts)
        {
            message.Status = OutboxStatuses.Failed;
        }
        else
        {
            message.Status = OutboxStatuses.Pending;
            message.NextAttemptAt = now.Add(TimeSpan.FromSeconds(Math.Min(600, Math.Pow(2, message.Attempts) * 10)));
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

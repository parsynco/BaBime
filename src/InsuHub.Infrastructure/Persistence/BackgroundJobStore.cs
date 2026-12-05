using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace InsuHub.Infrastructure.Persistence;

/// <summary>A unit of deferred work that must survive process restarts.</summary>
public sealed record BackgroundJob(Guid Id, string? TenantCode, string JobType, string Payload);

/// <summary>Durable queue abstraction used by the inquiry executor and maintenance jobs.</summary>
public interface IBackgroundJobStore
{
    Task EnqueueAsync(BackgroundJob job, TimeSpan dueIn, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<BackgroundJob>> LeaseAsync(
        int max,
        TimeSpan lease,
        CancellationToken cancellationToken = default);

    Task CompleteAsync(Guid jobId, CancellationToken cancellationToken = default);

    Task FailAsync(Guid jobId, string failureMessage, CancellationToken cancellationToken = default);
}

public sealed class BackgroundJobsOptions
{
    public bool Durable { get; set; }

    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(2);

    public int MaxAttempts { get; set; } = 5;
}

public sealed class EfBackgroundJobStore(
    IDbContextFactory<InsuHubDbContext> contextFactory,
    BackgroundJobsOptions options,
    TimeProvider timeProvider) : IBackgroundJobStore
{
    private static readonly JsonSerializerOptions PayloadJson = new(JsonSerializerDefaults.Web);

    public async Task EnqueueAsync(
        BackgroundJob job,
        TimeSpan dueIn,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(job);

        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var now = timeProvider.GetUtcNow();
        db.BackgroundJobs.Add(new BackgroundJobRecord
        {
            Id = job.Id,
            TenantCode = job.TenantCode,
            JobType = job.JobType,
            Payload = job.Payload,
            Status = BackgroundJobStatus.Pending,
            Attempts = 0,
            NextAttemptAt = now.Add(dueIn),
            CreatedAt = now,
            UpdatedAt = now,
        });

        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException)
        {
            // Deduplicated enqueue: a job with the same key is already queued.
        }
    }

    public async Task<IReadOnlyList<BackgroundJob>> LeaseAsync(
        int max,
        TimeSpan lease,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var now = timeProvider.GetUtcNow();

        var candidates = (await db.BackgroundJobs
            .AsNoTracking()
            .Where(job => job.Status == BackgroundJobStatus.Pending && job.NextAttemptAt <= now)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false))
            .OrderBy(job => job.NextAttemptAt)
            .Take(Math.Clamp(max, 1, 100))
            .ToList();

        var leased = new List<BackgroundJob>(candidates.Count);
        foreach (var candidate in candidates)
        {
            var updated = await db.BackgroundJobs
                .Where(job => job.Id == candidate.Id && job.Status == BackgroundJobStatus.Pending)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(job => job.Status, BackgroundJobStatus.Running)
                        .SetProperty(job => job.UpdatedAt, now)
                        .SetProperty(job => job.LastError, (string?)null),
                    cancellationToken)
                .ConfigureAwait(false);

            if (updated == 1)
            {
                leased.Add(new BackgroundJob(candidate.Id, candidate.TenantCode, candidate.JobType, candidate.Payload));
            }
        }

        // Recover jobs abandoned by a crashed instance.
        var staleBefore = now - lease;
        await db.BackgroundJobs
            .Where(job => job.Status == BackgroundJobStatus.Running && job.UpdatedAt <= staleBefore)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(job => job.Status, BackgroundJobStatus.Pending)
                    .SetProperty(job => job.NextAttemptAt, now),
                cancellationToken)
            .ConfigureAwait(false);

        return leased;
    }

    public async Task CompleteAsync(Guid jobId, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await db.BackgroundJobs
            .Where(job => job.Id == jobId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(job => job.Status, BackgroundJobStatus.Completed)
                    .SetProperty(job => job.UpdatedAt, timeProvider.GetUtcNow()),
                cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task FailAsync(Guid jobId, string failureMessage, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var job = await db.BackgroundJobs
            .FirstOrDefaultAsync(candidate => candidate.Id == jobId, cancellationToken)
            .ConfigureAwait(false);

        if (job is null)
        {
            return;
        }

        var now = timeProvider.GetUtcNow();
        job.Attempts++;
        job.LastError = failureMessage.Length > 1000 ? failureMessage[..1000] : failureMessage;
        job.UpdatedAt = now;

        if (job.Attempts >= options.MaxAttempts)
        {
            job.Status = BackgroundJobStatus.Failed;
        }
        else
        {
            job.Status = BackgroundJobStatus.Pending;
            job.NextAttemptAt = now.Add(TimeSpan.FromSeconds(Math.Min(300, Math.Pow(2, job.Attempts) * 5)));
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, PayloadJson);

    public static T? Deserialize<T>(string payload)
    {
        try
        {
            return JsonSerializer.Deserialize<T>(payload, PayloadJson);
        }
        catch (JsonException)
        {
            return default;
        }
    }
}

using System.Collections.Concurrent;
using Babimeh.Application.Identity;
using Babimeh.Domain.Identity;
using Babimeh.Infrastructure.Persistence;
using Babimeh.Infrastructure.Persistence.Aggregates;

namespace Babimeh.Infrastructure.Identity;

/// <summary>Single-instance throttle used when no database is configured.</summary>
public sealed class InMemoryStaffLoginThrottle(StaffLoginThrottleOptions options, TimeProvider timeProvider)
    : IStaffLoginThrottle
{
    private readonly ConcurrentDictionary<string, List<DateTimeOffset>> _failures = new(StringComparer.Ordinal);

    public Task<bool> IsLockedAsync(string email, CancellationToken cancellationToken = default)
    {
        var normalized = StaffUser.NormalizeEmail(email);
        var now = timeProvider.GetUtcNow();
        if (!_failures.TryGetValue(normalized, out var failures))
        {
            return Task.FromResult(false);
        }

        lock (failures)
        {
            failures.RemoveAll(at => now - at > options.Window);
            var recent = failures.Count;
            var locked = recent >= options.MaxFailures
                && failures[^1].Add(options.Lock) > now;
            return Task.FromResult(locked);
        }
    }

    public Task RecordFailureAsync(string email, string? ipAddress, CancellationToken cancellationToken = default)
    {
        var normalized = StaffUser.NormalizeEmail(email);
        var now = timeProvider.GetUtcNow();
        var failures = _failures.GetOrAdd(normalized, _ => []);
        lock (failures)
        {
            failures.RemoveAll(at => now - at > options.Window);
            failures.Add(now);
        }

        return Task.CompletedTask;
    }

    public Task ResetAsync(string email, CancellationToken cancellationToken = default)
    {
        _failures.TryRemove(StaffUser.NormalizeEmail(email), out _);
        return Task.CompletedTask;
    }
}

/// <summary>Durable throttle backed by staff login attempt records.</summary>
public sealed class EfStaffLoginThrottle(
    IAggregateRepository repository,
    StaffLoginThrottleOptions options,
    TimeProvider timeProvider) : IStaffLoginThrottle
{
    private const string PlatformTenant = "platform";

    public async Task<bool> IsLockedAsync(string email, CancellationToken cancellationToken = default)
    {
        var normalized = StaffUser.NormalizeEmail(email);
        var attempts = await repository
            .ListByScopeAsync(PlatformTenant, AggregateRecordTypes.StaffLoginAttempt, normalized, cancellationToken)
            .ConfigureAwait(false);

        var now = timeProvider.GetUtcNow();
        var failures = attempts
            .Select(AggregateMappings.ToStaffLoginAttempt)
            .Where(attempt => !attempt.Succeeded && now - attempt.At <= options.Window)
            .OrderBy(attempt => attempt.At)
            .ToList();

        return failures.Count >= options.MaxFailures
            && failures[^1].At.Add(options.Lock) > now;
    }

    public async Task RecordFailureAsync(
        string email,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var normalized = StaffUser.NormalizeEmail(email);
        var now = timeProvider.GetUtcNow();
        await repository
            .InsertAsync(
                AggregateMappings.ToRecord(
                    new StaffLoginAttemptState
                    {
                        Email = normalized,
                        At = now,
                        Succeeded = false,
                        IpAddress = ipAddress,
                    },
                    Guid.NewGuid()),
                cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task ResetAsync(string email, CancellationToken cancellationToken = default)
    {
        var normalized = StaffUser.NormalizeEmail(email);
        var attempts = await repository
            .ListByScopeAsync(PlatformTenant, AggregateRecordTypes.StaffLoginAttempt, normalized, cancellationToken)
            .ConfigureAwait(false);

        foreach (var attempt in attempts)
        {
            await repository
                .DeleteAsync(attempt.TenantCode, attempt.RecordType, attempt.RecordId, cancellationToken)
                .ConfigureAwait(false);
        }
    }
}

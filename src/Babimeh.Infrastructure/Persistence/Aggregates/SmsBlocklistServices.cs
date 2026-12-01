using System.Collections.Concurrent;
using Babimeh.Application.Notifications;

namespace Babimeh.Infrastructure.Persistence.Aggregates;

/// <summary>Durable per-tenant SMS opt-out list (FR-NOTIF-005).</summary>
public sealed class AggregateSmsBlocklist(IAggregateRepository repository, TimeProvider timeProvider) : ISmsBlocklist
{
    public async Task<bool> IsBlockedAsync(
        string tenantCode,
        string phoneNumber,
        CancellationToken cancellationToken = default)
    {
        var normalized = PhoneNumbers.Normalize(phoneNumber);
        if (normalized is null)
        {
            return false;
        }

        var id = AggregateMappings.StableId($"sms-blocklist|{tenantCode}|{normalized}");
        var record = await repository
            .FindAsync(tenantCode, AggregateRecordTypes.SmsBlocklist, id, cancellationToken)
            .ConfigureAwait(false);
        return record is not null;
    }

    public async Task<IReadOnlyList<SmsBlocklistEntry>> ListAsync(
        string tenantCode,
        CancellationToken cancellationToken = default)
    {
        var records = await repository
            .ListAsync(tenantCode, AggregateRecordTypes.SmsBlocklist, cancellationToken)
            .ConfigureAwait(false);
        return records
            .Select(AggregateMappings.ToSmsBlocklist)
            .OrderByDescending(item => item.CreatedAt)
            .Select(item => new SmsBlocklistEntry(item.PhoneNumber, item.Reason, item.CreatedAt))
            .ToArray();
    }

    public async Task AddAsync(
        string tenantCode,
        string phoneNumber,
        string? reason,
        CancellationToken cancellationToken = default)
    {
        var normalized = PhoneNumbers.Normalize(phoneNumber)
            ?? throw new ArgumentException("Phone number is not valid.", nameof(phoneNumber));
        var state = new SmsBlocklistState
        {
            TenantCode = tenantCode,
            PhoneNumber = normalized,
            Reason = reason,
            CreatedAt = timeProvider.GetUtcNow(),
        };
        await repository
            .UpsertAsync(AggregateMappings.ToRecord(state), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task RemoveAsync(
        string tenantCode,
        string phoneNumber,
        CancellationToken cancellationToken = default)
    {
        var normalized = PhoneNumbers.Normalize(phoneNumber);
        if (normalized is null)
        {
            return;
        }

        var id = AggregateMappings.StableId($"sms-blocklist|{tenantCode}|{normalized}");
        await repository
            .DeleteAsync(tenantCode, AggregateRecordTypes.SmsBlocklist, id, cancellationToken)
            .ConfigureAwait(false);
    }
}

/// <summary>In-memory opt-out list for demo/test hosts.</summary>
public sealed class InMemorySmsBlocklist(TimeProvider timeProvider) : ISmsBlocklist
{
    private readonly ConcurrentDictionary<(string Tenant, string Phone), SmsBlocklistEntry> _items = new();

    public Task<bool> IsBlockedAsync(
        string tenantCode,
        string phoneNumber,
        CancellationToken cancellationToken = default)
    {
        var normalized = PhoneNumbers.Normalize(phoneNumber);
        return Task.FromResult(normalized is not null && _items.ContainsKey((tenantCode, normalized)));
    }

    public Task<IReadOnlyList<SmsBlocklistEntry>> ListAsync(
        string tenantCode,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<SmsBlocklistEntry>>(
            _items
                .Where(item => item.Key.Tenant == tenantCode)
                .Select(item => item.Value)
                .OrderByDescending(item => item.CreatedAt)
                .ToArray());

    public Task AddAsync(
        string tenantCode,
        string phoneNumber,
        string? reason,
        CancellationToken cancellationToken = default)
    {
        var normalized = PhoneNumbers.Normalize(phoneNumber)
            ?? throw new ArgumentException("Phone number is not valid.", nameof(phoneNumber));
        _items[(tenantCode, normalized)] = new SmsBlocklistEntry(normalized, reason, timeProvider.GetUtcNow());
        return Task.CompletedTask;
    }

    public Task RemoveAsync(
        string tenantCode,
        string phoneNumber,
        CancellationToken cancellationToken = default)
    {
        var normalized = PhoneNumbers.Normalize(phoneNumber);
        if (normalized is not null)
        {
            _items.TryRemove((tenantCode, normalized), out _);
        }

        return Task.CompletedTask;
    }
}

using System.Collections.Concurrent;

namespace Babimeh.Infrastructure.Persistence;

public sealed class InMemoryAggregateRepository : IAggregateRepository
{
    private readonly ConcurrentDictionary<string, ConcurrentDictionary<Guid, AggregateRecord>> _records = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, long> _sequences = new(StringComparer.Ordinal);

    private static string Key(string tenantCode, string recordType) => $"{tenantCode}|{recordType}";

    public Task<AggregateRecord?> FindAsync(string tenantCode, string recordType, Guid recordId, CancellationToken cancellationToken = default)
    {
        if (_records.TryGetValue(Key(tenantCode, recordType), out var dict) && dict.TryGetValue(recordId, out var rec))
        {
            return Task.FromResult<AggregateRecord?>(rec);
        }
        return Task.FromResult<AggregateRecord?>(null);
    }

    public Task<AggregateRecord?> FindByNaturalKeyAsync(string tenantCode, string recordType, string? scope, string naturalKey, CancellationToken cancellationToken = default)
    {
        if (_records.TryGetValue(Key(tenantCode, recordType), out var dict))
        {
            var rec = dict.Values.FirstOrDefault(r => r.NaturalKey == naturalKey && (scope == null || r.Scope == scope));
            return Task.FromResult(rec);
        }
        return Task.FromResult<AggregateRecord?>(null);
    }

    public Task<AggregateRecord?> FindAnyTenantAsync(string recordType, Guid recordId, CancellationToken cancellationToken = default)
    {
        foreach (var kv in _records)
        {
            if (kv.Key.EndsWith($"|{recordType}", StringComparison.Ordinal) && kv.Value.TryGetValue(recordId, out var rec))
            {
                return Task.FromResult<AggregateRecord?>(rec);
            }
        }
        return Task.FromResult<AggregateRecord?>(null);
    }

    public Task<AggregateRecord?> FindByLookupKeyAnyTenantAsync(string recordType, string lookupKey, CancellationToken cancellationToken = default)
    {
        foreach (var kv in _records)
        {
            if (kv.Key.EndsWith($"|{recordType}", StringComparison.Ordinal))
            {
                var rec = kv.Value.Values.FirstOrDefault(r => r.LookupKey == lookupKey);
                if (rec is not null) return Task.FromResult<AggregateRecord?>(rec);
            }
        }
        return Task.FromResult<AggregateRecord?>(null);
    }

    public Task<AggregateRecord?> FindByLookupKeyAsync(string tenantCode, string recordType, string lookupKey, CancellationToken cancellationToken = default)
    {
        if (_records.TryGetValue(Key(tenantCode, recordType), out var dict))
        {
            var rec = dict.Values.FirstOrDefault(r => r.LookupKey == lookupKey);
            return Task.FromResult(rec);
        }
        return Task.FromResult<AggregateRecord?>(null);
    }

    public Task<IReadOnlyList<AggregateRecord>> ListAsync(string tenantCode, string recordType, CancellationToken cancellationToken = default)
    {
        if (_records.TryGetValue(Key(tenantCode, recordType), out var dict))
        {
            return Task.FromResult<IReadOnlyList<AggregateRecord>>(dict.Values.ToArray());
        }
        return Task.FromResult<IReadOnlyList<AggregateRecord>>(Array.Empty<AggregateRecord>());
    }

    public Task<IReadOnlyList<AggregateRecord>> ListByParentAsync(string tenantCode, string recordType, Guid parentId, CancellationToken cancellationToken = default)
    {
        if (_records.TryGetValue(Key(tenantCode, recordType), out var dict))
        {
            return Task.FromResult<IReadOnlyList<AggregateRecord>>(dict.Values.Where(r => r.ParentId == parentId).ToArray());
        }
        return Task.FromResult<IReadOnlyList<AggregateRecord>>(Array.Empty<AggregateRecord>());
    }

    public Task<IReadOnlyList<AggregateRecord>> ListByOwnerAsync(string tenantCode, string recordType, Guid ownerId, CancellationToken cancellationToken = default)
    {
        if (_records.TryGetValue(Key(tenantCode, recordType), out var dict))
        {
            return Task.FromResult<IReadOnlyList<AggregateRecord>>(dict.Values.Where(r => r.OwnerId == ownerId).ToArray());
        }
        return Task.FromResult<IReadOnlyList<AggregateRecord>>(Array.Empty<AggregateRecord>());
    }

    public Task<IReadOnlyList<AggregateRecord>> ListByScopeAsync(string tenantCode, string recordType, string scope, CancellationToken cancellationToken = default)
    {
        if (_records.TryGetValue(Key(tenantCode, recordType), out var dict))
        {
            return Task.FromResult<IReadOnlyList<AggregateRecord>>(dict.Values.Where(r => r.Scope == scope).ToArray());
        }
        return Task.FromResult<IReadOnlyList<AggregateRecord>>(Array.Empty<AggregateRecord>());
    }

    public Task<IReadOnlyList<AggregateRecord>> ListByStatusesAsync(string tenantCode, string recordType, IReadOnlyCollection<string> statuses, CancellationToken cancellationToken = default)
    {
        if (_records.TryGetValue(Key(tenantCode, recordType), out var dict))
        {
            var set = new HashSet<string>(statuses, StringComparer.Ordinal);
            return Task.FromResult<IReadOnlyList<AggregateRecord>>(dict.Values.Where(r => r.Status is not null && set.Contains(r.Status)).ToArray());
        }
        return Task.FromResult<IReadOnlyList<AggregateRecord>>(Array.Empty<AggregateRecord>());
    }

    public Task<IReadOnlyList<AggregateRecord>> ListAllTenantsAsync(string recordType, IReadOnlyCollection<string> statuses, DateTimeOffset dueBefore, CancellationToken cancellationToken = default)
    {
        var result = new List<AggregateRecord>();
        var set = new HashSet<string>(statuses, StringComparer.Ordinal);
        foreach (var kv in _records)
        {
            if (kv.Key.EndsWith($"|{recordType}", StringComparison.Ordinal))
            {
                result.AddRange(kv.Value.Values.Where(r => r.Status is not null && set.Contains(r.Status) && r.CreatedAt <= dueBefore));
            }
        }
        return Task.FromResult<IReadOnlyList<AggregateRecord>>(result);
    }

    public Task<IReadOnlyList<AggregateRecord>> ListAllBeforeAsync(string recordType, DateTimeOffset createdAtBefore, int limit, CancellationToken cancellationToken = default)
    {
        var result = new List<AggregateRecord>();
        foreach (var kv in _records)
        {
            if (kv.Key.EndsWith($"|{recordType}", StringComparison.Ordinal))
            {
                result.AddRange(kv.Value.Values.Where(r => r.CreatedAt < createdAtBefore));
            }
        }
        return Task.FromResult<IReadOnlyList<AggregateRecord>>(result.OrderBy(r => r.CreatedAt).Take(limit).ToArray());
    }

    public Task InsertAsync(AggregateRecord record, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);
        var dict = _records.GetOrAdd(Key(record.TenantCode, record.RecordType), _ => new ConcurrentDictionary<Guid, AggregateRecord>());
        dict[record.RecordId] = record;
        return Task.CompletedTask;
    }

    public Task<bool> TryInsertAsync(AggregateRecord record, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);
        var dict = _records.GetOrAdd(Key(record.TenantCode, record.RecordType), _ => new ConcurrentDictionary<Guid, AggregateRecord>());
        return Task.FromResult(dict.TryAdd(record.RecordId, record));
    }

    public Task UpsertAsync(AggregateRecord record, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);
        var dict = _records.GetOrAdd(Key(record.TenantCode, record.RecordType), _ => new ConcurrentDictionary<Guid, AggregateRecord>());
        dict[record.RecordId] = record;
        return Task.CompletedTask;
    }

    public Task SaveAsync(AggregateRecord record, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);
        var dict = _records.GetOrAdd(Key(record.TenantCode, record.RecordType), _ => new ConcurrentDictionary<Guid, AggregateRecord>());
        dict[record.RecordId] = record;
        return Task.CompletedTask;
    }

    public Task DeleteAsync(string tenantCode, string recordType, Guid recordId, CancellationToken cancellationToken = default)
    {
        if (_records.TryGetValue(Key(tenantCode, recordType), out var dict))
        {
            dict.TryRemove(recordId, out _);
        }
        return Task.CompletedTask;
    }

    public Task<long> NextSequenceAsync(string tenantCode, string name, CancellationToken cancellationToken = default)
    {
        var key = $"{tenantCode}|{name}";
        var val = _sequences.AddOrUpdate(key, 1, (_, v) => v + 1);
        return Task.FromResult(val);
    }
}

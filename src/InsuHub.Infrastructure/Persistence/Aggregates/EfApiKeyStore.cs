using InsuHub.Application.Identity;

namespace InsuHub.Infrastructure.Persistence.Aggregates;

public sealed class EfApiKeyStore(IAggregateRepository repository) : IApiKeyStore
{
    public async Task<IReadOnlyList<ApiKey>> ListForTenantAsync(string tenantCode, CancellationToken cancellationToken = default)
    {
        var records = await repository.ListAsync(tenantCode, AggregateRecordTypes.ApiKey, cancellationToken).ConfigureAwait(false);
        return records.Select(ToModel).OrderByDescending(k => k.CreatedAt).ToArray();
    }

    public async Task<ApiKey?> FindByPrefixAsync(string prefix, CancellationToken cancellationToken = default)
    {
        var record = await repository.FindByLookupKeyAnyTenantAsync(AggregateRecordTypes.ApiKey, prefix, cancellationToken).ConfigureAwait(false);
        return record is null ? null : ToModel(record);
    }

    public async Task<ApiKey?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var record = await repository.FindAnyTenantAsync(AggregateRecordTypes.ApiKey, id, cancellationToken).ConfigureAwait(false);
        return record is null ? null : ToModel(record);
    }

    public Task IssueAsync(ApiKey key, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(key);
        var state = new ApiKeyState
        {
            Id = key.Id,
            TenantCode = key.TenantCode,
            Name = key.Name,
            KeyPrefix = key.KeyPrefix,
            KeyHash = key.KeyHash,
            Scopes = key.Scopes,
            Active = key.Active,
            CreatedAt = key.CreatedAt,
            ExpiresAt = key.ExpiresAt,
            LastUsedAt = key.LastUsedAt,
            RevokedAt = key.RevokedAt,
        };
        return repository.UpsertAsync(AggregateMappings.ToRecord(state), cancellationToken);
    }

    public async Task RevokeAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var record = await repository.FindAnyTenantAsync(AggregateRecordTypes.ApiKey, id, cancellationToken).ConfigureAwait(false);
        if (record is null) return;
        var state = AggregateMappings.ToApiKeyState(record);
        state.Active = false;
        state.RevokedAt = DateTimeOffset.UtcNow;
        await repository.SaveAsync(AggregateMappings.ToRecord(state), cancellationToken).ConfigureAwait(false);
    }

    private static ApiKey ToModel(AggregateRecord record)
    {
        var s = AggregateMappings.ToApiKeyState(record);
        return new ApiKey(
            s.Id,
            s.TenantCode,
            s.Name,
            s.KeyPrefix,
            s.KeyHash,
            s.Scopes,
            s.Active,
            s.CreatedAt,
            s.ExpiresAt,
            s.LastUsedAt,
            s.RevokedAt);
    }
}

public sealed class InMemoryApiKeyStore : IApiKeyStore
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, ApiKey> _items = new();

    public Task<IReadOnlyList<ApiKey>> ListForTenantAsync(string tenantCode, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ApiKey>>(_items.Values.Where(k => k.TenantCode == tenantCode).OrderByDescending(k => k.CreatedAt).ToArray());

    public Task<ApiKey?> FindByPrefixAsync(string prefix, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.Values.FirstOrDefault(k => k.KeyPrefix == prefix));

    public Task<ApiKey?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.TryGetValue(id, out var key) ? key : null);

    public Task IssueAsync(ApiKey key, CancellationToken cancellationToken = default)
    {
        _items[key.Id] = key;
        return Task.CompletedTask;
    }

    public Task RevokeAsync(Guid id, CancellationToken cancellationToken = default)
    {
        if (_items.TryGetValue(id, out var k))
        {
            _items[id] = k with { Active = false, RevokedAt = DateTimeOffset.UtcNow };
        }
        return Task.CompletedTask;
    }
}

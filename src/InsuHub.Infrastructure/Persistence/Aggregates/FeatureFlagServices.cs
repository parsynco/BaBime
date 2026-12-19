using System.Collections.Concurrent;
using InsuHub.Application.Platform;
using InsuHub.Infrastructure.Persistence;

namespace InsuHub.Infrastructure.Persistence.Aggregates;

/// <summary>Durable per-tenant feature switches (FR-ADM-010).</summary>
public sealed class AggregateFeatureFlagService(IAggregateRepository repository, TimeProvider timeProvider)
    : IFeatureFlagService
{
    public async Task<IReadOnlyList<FeatureFlag>> ListAsync(
        string tenantCode,
        CancellationToken cancellationToken = default)
    {
        var records = await repository
            .ListAsync(tenantCode, AggregateRecordTypes.FeatureFlag, cancellationToken)
            .ConfigureAwait(false);
        var states = records
            .Select(AggregateMappings.ToFeatureFlag)
            .ToDictionary(state => state.Key, StringComparer.Ordinal);

        return FeatureFlagKeys.Catalog
            .Select(item => states.TryGetValue(item.Key, out var state)
                ? new FeatureFlag(state.Key, state.Enabled, state.UpdatedAt, state.UpdatedBy)
                : FeatureFlag.Default(item.Key, item.DefaultEnabled))
            .ToArray();
    }

    public async Task<bool> IsEnabledAsync(
        string tenantCode,
        string key,
        CancellationToken cancellationToken = default)
    {
        var id = AggregateMappings.StableId($"feature-flag|{tenantCode}|{key}");
        var record = await repository
            .FindAsync(tenantCode, AggregateRecordTypes.FeatureFlag, id, cancellationToken)
            .ConfigureAwait(false);
        if (record is null)
        {
            return FeatureFlagKeys.IsKnown(key)
                ? FeatureFlagKeys.DefaultEnabled(key)
                : true;
        }
        return AggregateMappings.ToFeatureFlag(record).Enabled;
    }

    public async Task SetAsync(
        string tenantCode,
        string key,
        bool enabled,
        string? updatedBy = null,
        CancellationToken cancellationToken = default)
    {
        if (!FeatureFlagKeys.IsKnown(key))
        {
            throw new ArgumentException("Unknown feature flag key.", nameof(key));
        }

        var now = timeProvider.GetUtcNow();
        var state = new FeatureFlagState
        {
            TenantCode = tenantCode,
            Key = key,
            Enabled = enabled,
            UpdatedAt = now,
            UpdatedBy = updatedBy,
        };
        await repository
            .UpsertAsync(AggregateMappings.ToRecord(state), cancellationToken)
            .ConfigureAwait(false);
    }
}

/// <summary>In-memory feature switches for demo/test hosts; unknown flags stay enabled.</summary>
public sealed class InMemoryFeatureFlagService(TimeProvider timeProvider) : IFeatureFlagService
{
    private readonly ConcurrentDictionary<(string Tenant, string Key), FeatureFlag> _flags = new();

    public Task<IReadOnlyList<FeatureFlag>> ListAsync(
        string tenantCode,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<FeatureFlag>>(
            FeatureFlagKeys.Catalog
                .Select(item => _flags.GetValueOrDefault((tenantCode, item.Key)) ?? FeatureFlag.Default(item.Key, item.DefaultEnabled))
                .ToArray());

    public Task<bool> IsEnabledAsync(
        string tenantCode,
        string key,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(_flags.TryGetValue((tenantCode, key), out var flag)
            ? flag.Enabled
            : (FeatureFlagKeys.IsKnown(key) ? FeatureFlagKeys.DefaultEnabled(key) : true));

    public Task SetAsync(
        string tenantCode,
        string key,
        bool enabled,
        string? updatedBy = null,
        CancellationToken cancellationToken = default)
    {
        if (!FeatureFlagKeys.IsKnown(key))
        {
            throw new ArgumentException("Unknown feature flag key.", nameof(key));
        }

        _flags[(tenantCode, key)] = new FeatureFlag(key, enabled, timeProvider.GetUtcNow(), updatedBy);
        return Task.CompletedTask;
    }
}

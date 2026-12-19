using System.Collections.Concurrent;
using InsuHub.Application.Tenancy;
using InsuHub.Domain.Tenancy;

namespace InsuHub.Infrastructure.Tenancy;

public sealed class InMemoryTenantConfigService : ITenantConfigService
{
    private static readonly IReadOnlyList<ConfigKeySchema> Schemas =
    [
        new ConfigKeySchema { Key = "payment_link.max_resend", ValueType = "int", ConstraintsJson = "{\"min\":0,\"max\":100}", DefaultValueJson = "3" },
        new ConfigKeySchema { Key = "payment_link.expiry_seconds", ValueType = "int", ConstraintsJson = "{\"min\":60,\"max\":86400}", DefaultValueJson = "3600" },
        new ConfigKeySchema { Key = "reassign_issuer.allowed_statuses", ValueType = "json", ConstraintsJson = null, DefaultValueJson = "[]" },
        new ConfigKeySchema { Key = "accountant.seller_info_mode", ValueType = "string", ConstraintsJson = "{\"allowed\":[\"snapshot\",\"full\"]}", DefaultValueJson = "\"snapshot\"" },
        new ConfigKeySchema { Key = "support_pool.default_rule", ValueType = "json", ConstraintsJson = null, DefaultValueJson = "{}" },
        new ConfigKeySchema { Key = "support_payment_link.reason_types", ValueType = "json", ConstraintsJson = null, DefaultValueJson = "[]" },
        new ConfigKeySchema { Key = "payment.leg1_source_account_required", ValueType = "bool", ConstraintsJson = null, DefaultValueJson = "false" },
        new ConfigKeySchema { Key = "default_seller_id", ValueType = "string", ConstraintsJson = null, DefaultValueJson = "null" },
    ];

    private readonly ConcurrentDictionary<(string Tenant, string Key), TenantConfig> _values = new();

    public Task<IReadOnlyList<ConfigKeySchema>> ListSchemaAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(Schemas);

    public Task<ConfigKeySchema?> FindSchemaAsync(string key, CancellationToken cancellationToken = default) =>
        Task.FromResult(Schemas.FirstOrDefault(schema => string.Equals(schema.Key, key, StringComparison.Ordinal)));

    public Task<string> GetValueJsonAsync(string tenantCode, string key, CancellationToken cancellationToken = default)
    {
        if (_values.TryGetValue((tenantCode, key), out var row))
        {
            return Task.FromResult(row.ValueJson);
        }

        var schema = Schemas.FirstOrDefault(item => string.Equals(item.Key, key, StringComparison.Ordinal))
            ?? throw new ArgumentException($"Unknown config key '{key}'.", nameof(key));
        return Task.FromResult(schema.DefaultValueJson);
    }

    public Task<TenantConfig?> FindAsync(string tenantCode, string key, CancellationToken cancellationToken = default)
    {
        _values.TryGetValue((tenantCode, key), out var row);
        return Task.FromResult(row);
    }

    public Task<IReadOnlyList<TenantConfig>> ListAsync(string tenantCode, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<TenantConfig>>(
            _values.Where(pair => string.Equals(pair.Key.Tenant, tenantCode, StringComparison.Ordinal))
                .Select(pair => pair.Value)
                .OrderBy(item => item.Key, StringComparer.Ordinal)
                .ToArray());

    public Task SetAsync(string tenantCode, string key, string valueJson, string? updatedBy = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentException.ThrowIfNullOrWhiteSpace(valueJson);

        var schema = Schemas.FirstOrDefault(item => string.Equals(item.Key, key, StringComparison.Ordinal))
            ?? throw new ArgumentException($"Unknown config key '{key}'.", nameof(key));
        TenantConfigValueValidator.Validate(schema, valueJson);

        _values[(tenantCode, key)] = new TenantConfig
        {
            TenantCode = tenantCode,
            Key = key,
            ValueJson = valueJson,
            UpdatedAt = DateTimeOffset.UtcNow,
            UpdatedBy = updatedBy,
        };
        return Task.CompletedTask;
    }
}
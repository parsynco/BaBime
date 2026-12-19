using InsuHub.Application.Tenancy;
using InsuHub.Domain.Tenancy;
using InsuHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuHub.Infrastructure.Tenancy;

public sealed class TenantConfigService(InsuHubDbContext db, TimeProvider timeProvider) : ITenantConfigService
{
    public async Task<IReadOnlyList<ConfigKeySchema>> ListSchemaAsync(CancellationToken cancellationToken = default)
        => await db.ConfigKeySchemas.AsNoTracking().OrderBy(schema => schema.Key).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<ConfigKeySchema?> FindSchemaAsync(string key, CancellationToken cancellationToken = default)
        => db.ConfigKeySchemas.AsNoTracking().FirstOrDefaultAsync(schema => schema.Key == key, cancellationToken);

    public async Task<string> GetValueJsonAsync(string tenantCode, string key, CancellationToken cancellationToken = default)
    {
        var row = await db.TenantConfigs.AsNoTracking()
            .FirstOrDefaultAsync(config => config.TenantCode == tenantCode && config.Key == key, cancellationToken)
            .ConfigureAwait(false);
        if (row is not null)
        {
            return row.ValueJson;
        }

        var schema = await FindSchemaAsync(key, cancellationToken).ConfigureAwait(false)
            ?? throw new ArgumentException($"Unknown config key '{key}'.", nameof(key));
        return schema.DefaultValueJson;
    }

    public Task<TenantConfig?> FindAsync(string tenantCode, string key, CancellationToken cancellationToken = default)
        => db.TenantConfigs.AsNoTracking()
            .FirstOrDefaultAsync(config => config.TenantCode == tenantCode && config.Key == key, cancellationToken);

    public async Task<IReadOnlyList<TenantConfig>> ListAsync(string tenantCode, CancellationToken cancellationToken = default)
        => await db.TenantConfigs.AsNoTracking()
            .Where(config => config.TenantCode == tenantCode)
            .OrderBy(config => config.Key)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task SetAsync(string tenantCode, string key, string valueJson, string? updatedBy = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentException.ThrowIfNullOrWhiteSpace(valueJson);

        var schema = await db.ConfigKeySchemas.FirstOrDefaultAsync(item => item.Key == key, cancellationToken).ConfigureAwait(false)
            ?? throw new ArgumentException($"Unknown config key '{key}'.", nameof(key));

        TenantConfigValueValidator.Validate(schema, valueJson);

        var existing = await db.TenantConfigs
            .FirstOrDefaultAsync(config => config.TenantCode == tenantCode && config.Key == key, cancellationToken)
            .ConfigureAwait(false);

        var now = timeProvider.GetUtcNow();
        if (existing is null)
        {
            db.TenantConfigs.Add(new TenantConfig
            {
                TenantCode = tenantCode,
                Key = key,
                ValueJson = valueJson,
                UpdatedAt = now,
                UpdatedBy = updatedBy,
            });
        }
        else
        {
            existing.ValueJson = valueJson;
            existing.UpdatedAt = now;
            existing.UpdatedBy = updatedBy;
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
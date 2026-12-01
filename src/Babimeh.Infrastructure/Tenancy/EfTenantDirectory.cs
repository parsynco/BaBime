using Babimeh.Application.Tenancy;
using Babimeh.Domain.Tenancy;
using Babimeh.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Babimeh.Infrastructure.Tenancy;

/// <summary>
/// tenant PostgreSQL. factory
/// (singleton) DbContext scoped.
/// </summary>
public sealed class EfTenantDirectory(IDbContextFactory<BabimehDbContext> contextFactory)
    : ITenantDirectory
{
    public async Task<Tenant?> FindByCodeAsync(string code, CancellationToken cancellationToken = default)
    {
        var normalized = Tenant.NormalizeCode(code);
        if (normalized.Length == 0)
        {
            return null;
        }

        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        return await context.Tenants
            .AsNoTracking()
            .SingleOrDefaultAsync(tenant => tenant.Code == normalized, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<Tenant>> ListAsync(
        CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        return await context.Tenants
            .AsNoTracking()
            .OrderBy(tenant => tenant.Branding.DisplayName)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task CreateAsync(Tenant tenant, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tenant);

        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        context.Tenants.Add(tenant);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> UpdateAsync(
        Tenant tenant,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tenant);

        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        var existing = await context.Tenants
            .SingleOrDefaultAsync(item => item.Code == tenant.Code, cancellationToken)
            .ConfigureAwait(false);
        if (existing is null)
        {
            return false;
        }

        existing.Branding = tenant.Branding;
        existing.Status = tenant.Status;
        existing.CustomDomain = tenant.CustomDomain;
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }
}

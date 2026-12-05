using InsuHub.Application.Billing;
using InsuHub.Domain.Billing;
using InsuHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuHub.Infrastructure.Billing;

public sealed class EfSubscriptionPlanStore(IDbContextFactory<InsuHubDbContext> contextFactory)
    : ISubscriptionPlanStore
{
    public async Task<IReadOnlyList<SubscriptionPlan>> ListAsync(CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        return await context.SubscriptionPlans
            .AsNoTracking()
            .OrderBy(plan => plan.Code)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<SubscriptionPlan?> FindAsync(
        string code,
        CancellationToken cancellationToken = default)
    {
        var normalized = SubscriptionPlan.NormalizeCode(code);
        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        return await context.SubscriptionPlans
            .AsNoTracking()
            .SingleOrDefaultAsync(plan => plan.Code == normalized, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task AddAsync(SubscriptionPlan plan, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);
        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        context.SubscriptionPlans.Add(plan);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> UpdateAsync(SubscriptionPlan plan, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);
        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        var existing = await context.SubscriptionPlans
            .SingleOrDefaultAsync(current => current.Code == plan.Code, cancellationToken)
            .ConfigureAwait(false);

        if (existing is null)
        {
            return false;
        }

        context.Entry(existing).CurrentValues.SetValues(plan);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }
}

public sealed class EfTenantSubscriptionStore(IDbContextFactory<InsuHubDbContext> contextFactory)
    : ITenantSubscriptionStore
{
    public async Task<TenantSubscription?> FindAsync(
        string tenantCode,
        CancellationToken cancellationToken = default)
    {
        var code = (tenantCode ?? string.Empty).Trim().ToLowerInvariant();
        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        return await context.TenantSubscriptions
            .AsNoTracking()
            .SingleOrDefaultAsync(subscription => subscription.TenantCode == code, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<TenantSubscription>> ListAsync(
        CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        return await context.TenantSubscriptions
            .AsNoTracking()
            .OrderBy(subscription => subscription.TenantCode)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task UpsertAsync(
        TenantSubscription subscription,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        var existing = await context.TenantSubscriptions
            .SingleOrDefaultAsync(
                current => current.TenantCode == subscription.TenantCode,
                cancellationToken)
            .ConfigureAwait(false);

        if (existing is null)
        {
            context.TenantSubscriptions.Add(subscription);
        }
        else
        {
            context.Entry(existing).CurrentValues.SetValues(subscription);
        }

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

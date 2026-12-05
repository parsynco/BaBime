using InsuHub.Application.Billing;
using InsuHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuHub.Infrastructure.Billing;

public sealed class EfReferralStore(IDbContextFactory<InsuHubDbContext> contextFactory) : IReferralStore
{
    public async Task<TenantReferral?> FindByReferredAsync(
        string referredTenantCode,
        CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await context.TenantReferrals
            .AsNoTracking()
            .SingleOrDefaultAsync(
                referral => referral.ReferredTenantCode == referredTenantCode,
                cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task AddAsync(TenantReferral referral, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(referral);
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        context.TenantReferrals.Add(referral);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task SaveAsync(TenantReferral referral, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(referral);
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        context.TenantReferrals.Update(referral);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

public sealed class InMemoryReferralStore : IReferralStore
{
    private readonly object _gate = new();
    private readonly List<TenantReferral> _referrals = [];

    public Task<TenantReferral?> FindByReferredAsync(
        string referredTenantCode,
        CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            return Task.FromResult(_referrals.FirstOrDefault(referral =>
                string.Equals(referral.ReferredTenantCode, referredTenantCode, StringComparison.Ordinal)));
        }
    }

    public Task AddAsync(TenantReferral referral, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            _referrals.Add(referral);
        }

        return Task.CompletedTask;
    }

    public Task SaveAsync(TenantReferral referral, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;
}

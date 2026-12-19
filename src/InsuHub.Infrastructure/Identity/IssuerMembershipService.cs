using InsuHub.Application.Identity;
using InsuHub.Domain.Identity;
using InsuHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuHub.Infrastructure.Identity;

public sealed class IssuerMembershipService(InsuHubDbContext db) : IIssuerMembershipService
{
    public async Task<IssuerMembership> AddAsync(
        Guid userId,
        string tenantCode,
        CancellationToken cancellationToken = default)
    {
        var normalized = (tenantCode ?? string.Empty).Trim().ToLowerInvariant();
        var existing = await db.IssuerMemberships
            .FirstOrDefaultAsync(m => m.UserId == userId && m.TenantCode == normalized, cancellationToken)
            .ConfigureAwait(false);
        if (existing is not null)
        {
            existing.Status = IssuerMembershipStatus.Active;
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return existing;
        }

        var membership = new IssuerMembership
        {
            UserId = userId,
            TenantCode = normalized,
            Status = IssuerMembershipStatus.Active,
        };
        db.IssuerMemberships.Add(membership);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return membership;
    }

    public Task<IReadOnlyList<IssuerMembership>> ListForTenantAsync(
        string tenantCode,
        CancellationToken cancellationToken = default)
    {
        var normalized = (tenantCode ?? string.Empty).Trim().ToLowerInvariant();
        return db.IssuerMemberships.AsNoTracking()
            .Where(m => m.TenantCode == normalized)
            .ToListAsync(cancellationToken)
            .ContinueWith(t => (IReadOnlyList<IssuerMembership>)t.Result, cancellationToken);
    }

    public Task<IReadOnlyList<IssuerMembership>> ListForUserAsync(
        Guid userId,
        CancellationToken cancellationToken = default) =>
        db.IssuerMemberships.AsNoTracking()
            .Where(m => m.UserId == userId)
            .ToListAsync(cancellationToken)
            .ContinueWith(t => (IReadOnlyList<IssuerMembership>)t.Result, cancellationToken);

    public async Task<bool> IsActiveAsync(
        Guid userId,
        string tenantCode,
        CancellationToken cancellationToken = default)
    {
        var normalized = (tenantCode ?? string.Empty).Trim().ToLowerInvariant();
        return await db.IssuerMemberships.AsNoTracking()
            .AnyAsync(m => m.UserId == userId && m.TenantCode == normalized && m.Status == IssuerMembershipStatus.Active, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<bool> SuspendAsync(
        Guid userId,
        string tenantCode,
        CancellationToken cancellationToken = default)
    {
        var normalized = (tenantCode ?? string.Empty).Trim().ToLowerInvariant();
        var m = await db.IssuerMemberships
            .FirstOrDefaultAsync(x => x.UserId == userId && x.TenantCode == normalized, cancellationToken)
            .ConfigureAwait(false);
        if (m is null) return false;
        m.Status = IssuerMembershipStatus.Suspended;
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<bool> ActivateAsync(
        Guid userId,
        string tenantCode,
        CancellationToken cancellationToken = default)
    {
        var normalized = (tenantCode ?? string.Empty).Trim().ToLowerInvariant();
        var m = await db.IssuerMemberships
            .FirstOrDefaultAsync(x => x.UserId == userId && x.TenantCode == normalized, cancellationToken)
            .ConfigureAwait(false);
        if (m is null) return false;
        m.Status = IssuerMembershipStatus.Active;
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }
}
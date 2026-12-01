using Babimeh.Application.Identity;
using Babimeh.Domain.Identity;
using Babimeh.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Babimeh.Infrastructure.Identity;

/// <summary>
/// staff PostgreSQL. tenant IgnoreQueryFilters
/// tenant tenant_code
/// tenant.
/// </summary>
public sealed class EfStaffDirectory(IDbContextFactory<BabimehDbContext> contextFactory)
    : IStaffDirectory
{
    public async Task<StaffUser?> FindByEmailAsync(
        string email,
        CancellationToken cancellationToken = default)
    {
        var normalized = StaffUser.NormalizeEmail(email);
        if (normalized.Length == 0)
        {
            return null;
        }

        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        return await context.StaffUsers
            .IgnoreQueryFilters()
            .AsNoTracking()
            .SingleOrDefaultAsync(user => user.Email == normalized, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<StaffUser?> FindByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        return await context.StaffUsers
            .IgnoreQueryFilters()
            .AsNoTracking()
            .SingleOrDefaultAsync(user => user.Id == id, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<StaffUser>> ListAsync(
        CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        return await context.StaffUsers
            .AsNoTracking()
            .OrderBy(user => user.DisplayName)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<StaffUser>> ListForTenantAsync(
        string tenantCode,
        CancellationToken cancellationToken = default)
    {
        var normalized = (tenantCode ?? string.Empty).Trim();
        if (normalized.Length == 0)
        {
            return [];
        }

        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        // CreatedAt SQLite (DateTimeOffset)
        // /.
        var users = await context.StaffUsers
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(user => user.TenantCode == normalized)
            .OrderBy(user => user.DisplayName)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return users
            .OrderBy(user => user.CreatedAt)
            .ThenBy(user => user.DisplayName, StringComparer.Ordinal)
            .ToArray();
    }

    public async Task<int> CountAsync(CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        return await context.StaffUsers
            .CountAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task UpdateLastLoginAsync(
        Guid id,
        DateTimeOffset at,
        CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        var user = await context.StaffUsers
            .IgnoreQueryFilters()
            .SingleOrDefaultAsync(existing => existing.Id == id, cancellationToken)
            .ConfigureAwait(false);

        if (user is null)
        {
            return;
        }

        user.LastLoginAt = at;
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task AddAsync(StaffUser user, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);

        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        context.StaffUsers.Add(user);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> UpdateAsync(StaffUser user, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);

        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        var existing = await context.StaffUsers
            .IgnoreQueryFilters()
            .SingleOrDefaultAsync(current => current.Id == user.Id, cancellationToken)
            .ConfigureAwait(false);

        if (existing is null)
        {
            return false;
        }

        // Id/Email/TenantCode.
        context.Entry(existing).CurrentValues.SetValues(user);
        existing.LastLoginAt = user.LastLoginAt;
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        var existing = await context.StaffUsers
            .IgnoreQueryFilters()
            .SingleOrDefaultAsync(user => user.Id == id, cancellationToken)
            .ConfigureAwait(false);

        if (existing is null)
        {
            return false;
        }

        context.StaffUsers.Remove(existing);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }
}

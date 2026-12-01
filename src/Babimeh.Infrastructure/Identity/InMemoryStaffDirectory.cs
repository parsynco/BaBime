using Babimeh.Application.Common;
using Babimeh.Application.Identity;
using Babimeh.Domain.Identity;

namespace Babimeh.Infrastructure.Identity;

/// <summary>
/// fallback PostgreSQL. singleton store
/// tenant tenant
/// claim.
/// </summary>
public sealed class InMemoryStaffDirectory : IStaffDirectory
{
    private readonly InMemoryStaffStore _store;
    private readonly ITenantContext _tenantContext;

    public InMemoryStaffDirectory(
        InMemoryStaffStore store,
        ITenantContext tenantContext)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(tenantContext);

        _store = store;
        _tenantContext = tenantContext;
    }

    public Task<StaffUser?> FindByEmailAsync(
        string email,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(_store.FindByEmail(email));
    }

    public Task<StaffUser?> FindByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(_store.FindById(id));
    }

    public Task<IReadOnlyList<StaffUser>> ListAsync(
        CancellationToken cancellationToken = default)
    {
        var users = _store.Snapshot();
        IReadOnlyList<StaffUser> visible = _tenantContext.IsPlatformAdmin
            ? users.OrderBy(user => user.DisplayName, StringComparer.Ordinal).ToArray()
            : _tenantContext.TenantCode is { Length: > 0 } code
                ? users
                    .Where(user => user.TenantCode == code)
                    .OrderBy(user => user.DisplayName, StringComparer.Ordinal)
                    .ToArray()
                : [];

        return Task.FromResult(visible);
    }

    public Task<IReadOnlyList<StaffUser>> ListForTenantAsync(
        string tenantCode,
        CancellationToken cancellationToken = default)
    {
        var normalized = (tenantCode ?? string.Empty).Trim();
        IReadOnlyList<StaffUser> users = _store.Snapshot()
            .Where(user => string.Equals(user.TenantCode, normalized, StringComparison.Ordinal))
            .OrderBy(user => user.CreatedAt)
            .ThenBy(user => user.DisplayName, StringComparer.Ordinal)
            .ToArray();

        return Task.FromResult(users);
    }

    public async Task<int> CountAsync(CancellationToken cancellationToken = default)
    {
        var users = await ListAsync(cancellationToken).ConfigureAwait(false);
        return users.Count;
    }

    public Task UpdateLastLoginAsync(
        Guid id,
        DateTimeOffset at,
        CancellationToken cancellationToken = default)
    {
        _store.UpdateLastLogin(id, at);
        return Task.CompletedTask;
    }

    public Task AddAsync(StaffUser user, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);

        if (!_store.Add(user))
        {
            throw new InvalidOperationException($"Staff user '{user.Email}' already exists.");
        }

        return Task.CompletedTask;
    }

    public Task<bool> UpdateAsync(StaffUser user, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        return Task.FromResult(_store.Update(user));
    }

    public Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_store.Remove(id));
}

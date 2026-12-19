using InsuHub.Application.Identity;
using InsuHub.Domain.Identity;

namespace InsuHub.Infrastructure.Identity;

public sealed class InMemoryIssuerMembershipService : IIssuerMembershipService
{
    private readonly Dictionary<(Guid UserId, string TenantCode), IssuerMembership> _store = new();

    public Task<IssuerMembership> AddAsync(Guid userId, string tenantCode, CancellationToken cancellationToken = default)
    {
        var normalized = (tenantCode ?? string.Empty).Trim().ToLowerInvariant();
        var key = (userId, normalized);
        if (_store.TryGetValue(key, out var existing))
        {
            existing.Status = IssuerMembershipStatus.Active;
            return Task.FromResult(existing);
        }
        var m = new IssuerMembership { UserId = userId, TenantCode = normalized, Status = IssuerMembershipStatus.Active };
        _store[key] = m;
        return Task.FromResult(m);
    }

    public Task<IReadOnlyList<IssuerMembership>> ListForTenantAsync(string tenantCode, CancellationToken cancellationToken = default)
    {
        var normalized = (tenantCode ?? string.Empty).Trim().ToLowerInvariant();
        var list = _store.Values.Where(m => m.TenantCode == normalized).ToList();
        return Task.FromResult<IReadOnlyList<IssuerMembership>>(list);
    }

    public Task<IReadOnlyList<IssuerMembership>> ListForUserAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var list = _store.Values.Where(m => m.UserId == userId).ToList();
        return Task.FromResult<IReadOnlyList<IssuerMembership>>(list);
    }

    public Task<bool> IsActiveAsync(Guid userId, string tenantCode, CancellationToken cancellationToken = default)
    {
        var normalized = (tenantCode ?? string.Empty).Trim().ToLowerInvariant();
        var ok = _store.TryGetValue((userId, normalized), out var m) && m.Status == IssuerMembershipStatus.Active;
        return Task.FromResult(ok);
    }

    public Task<bool> SuspendAsync(Guid userId, string tenantCode, CancellationToken cancellationToken = default)
    {
        var normalized = (tenantCode ?? string.Empty).Trim().ToLowerInvariant();
        if (!_store.TryGetValue((userId, normalized), out var m)) return Task.FromResult(false);
        m.Status = IssuerMembershipStatus.Suspended;
        return Task.FromResult(true);
    }

    public Task<bool> ActivateAsync(Guid userId, string tenantCode, CancellationToken cancellationToken = default)
    {
        var normalized = (tenantCode ?? string.Empty).Trim().ToLowerInvariant();
        if (!_store.TryGetValue((userId, normalized), out var m)) return Task.FromResult(false);
        m.Status = IssuerMembershipStatus.Active;
        return Task.FromResult(true);
    }
}
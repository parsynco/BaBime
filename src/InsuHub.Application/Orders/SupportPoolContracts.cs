using InsuHub.Domain.Orders;

namespace InsuHub.Application.Orders;

public interface ISupportPoolService
{
    Task<SupportPool> EnsureDefaultPoolAsync(string tenantCode, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<SupportPool>> ListPoolsAsync(string tenantCode, CancellationToken cancellationToken = default);
    Task<SupportPool> AddPoolAsync(string tenantCode, string name, bool isDefault, string? rulesJson, int priority, CancellationToken cancellationToken = default);
    Task AddMemberAsync(Guid poolId, Guid supportUserId, CancellationToken cancellationToken = default);
    Task RemoveMemberAsync(Guid poolId, Guid supportUserId, CancellationToken cancellationToken = default);
    Task<Guid?> PickAssigneeAsync(string tenantCode, string? orderType, CancellationToken cancellationToken = default);
}
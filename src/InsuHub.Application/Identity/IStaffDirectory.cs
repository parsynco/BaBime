using InsuHub.Domain.Identity;

namespace InsuHub.Application.Identity;

public interface IStaffDirectory
{
    /// <summary>For login; global email lookup before tenant is known.</summary>
    Task<StaffUser?> FindByEmailAsync(string email, CancellationToken cancellationToken = default);

    Task<StaffUser?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<StaffUser>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>Users of a specific tenant; for user management and dashboard (FR-TNT-001/002).</summary>
    Task<IReadOnlyList<StaffUser>> ListForTenantAsync(
        string tenantCode,
        CancellationToken cancellationToken = default);

    Task<int> CountAsync(CancellationToken cancellationToken = default);

    Task UpdateLastLoginAsync(
        Guid id,
        DateTimeOffset at,
        CancellationToken cancellationToken = default);

    /// <summary> Invited user.</summary>
    Task AddAsync(StaffUser user, CancellationToken cancellationToken = default);

    /// <summary>Persist role/status/password changes; false means record not found.</summary>
    Task<bool> UpdateAsync(StaffUser user, CancellationToken cancellationToken = default);

    Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}

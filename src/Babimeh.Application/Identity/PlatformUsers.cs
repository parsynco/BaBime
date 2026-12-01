using Babimeh.Domain.Identity;

namespace Babimeh.Application.Identity;

public sealed record PlatformUserInviteCommand(
    string Email,
    string DisplayName,
    string Role,
    StaffActor Actor);

public sealed record PlatformUserActionCommand(Guid UserId, StaffActor Actor);

/// <summary>
/// Platform accounts (FR-ADM-007): support and admin users have no tenant and are managed only
/// from the platform panel. Tenant users stay in <see cref="ITenantUserService"/>.
/// </summary>
public interface IPlatformUserService
{
    Task<IReadOnlyList<StaffUser>> ListAsync(CancellationToken cancellationToken = default);

    Task<StaffManagementResult> InviteAsync(
        PlatformUserInviteCommand command,
        CancellationToken cancellationToken = default);

    Task<StaffManagementResult> SuspendAsync(
        PlatformUserActionCommand command,
        CancellationToken cancellationToken = default);

    Task<StaffManagementResult> ActivateAsync(
        PlatformUserActionCommand command,
        CancellationToken cancellationToken = default);

    Task<StaffManagementResult> DeleteAsync(
        PlatformUserActionCommand command,
        CancellationToken cancellationToken = default);
}

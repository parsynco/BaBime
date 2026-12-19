using InsuHub.Domain.Identity;

namespace InsuHub.Application.Identity;

/// <summary>
/// Tenant admin tenant.
/// are managed only from platform admin panel (FR-TNT-002/008).
/// </summary>
public static class TenantStaffRoles
{
    public static readonly IReadOnlyList<string> Assignable =
    [
        StaffRoles.IssuanceExpert,
        StaffRoles.IssuanceSupervisor,
        StaffRoles.TenantAdmin,
        StaffRoles.TenantFinance,
        StaffRoles.Seller,
        StaffRoles.Support,
    ];

    public static bool IsAssignable(string? role) =>
        !string.IsNullOrWhiteSpace(role) && Assignable.Contains(role, StringComparer.Ordinal);
}

/// <summary>Actor performing user management operation; used for audit.</summary>
public sealed record StaffActor(Guid Id, string DisplayName, string? Email);

public sealed record StaffInviteCommand(
    string TenantCode,
    string Email,
    string DisplayName,
    string Role,
    StaffActor Actor);

public sealed record StaffRoleChangeCommand(
    string TenantCode,
    Guid UserId,
    string Role,
    StaffActor Actor);

public sealed record StaffUserActionCommand(
    string TenantCode,
    Guid UserId,
    StaffActor Actor);

public enum StaffManagementFailure
{
    None = 0,
    InvalidInput = 1,
    NotFound = 2,
    Forbidden = 3,
    DuplicateEmail = 4,
    LastAdministrator = 5,
    InviteInvalid = 6,
    InvalidState = 7,
    PlanLimitReached = 8,
}

public sealed record StaffManagementResult(
    bool Succeeded,
    StaffManagementFailure Failure,
    string? ErrorCode,
    string? ErrorMessage,
    StaffUser? User = null,
    string? InviteToken = null,
    DateTimeOffset? InviteExpiresAt = null)
{
    public static StaffManagementResult Ok(
        StaffUser? user = null,
        string? inviteToken = null,
        DateTimeOffset? inviteExpiresAt = null) =>
        new(true, StaffManagementFailure.None, null, null, user, inviteToken, inviteExpiresAt);

    public static StaffManagementResult Fail(
        StaffManagementFailure failure,
        string code,
        string message) =>
        new(false, failure, code, message);
}

/// <summary>
/// Tenant user management (FR-TNT-002): single-use
/// (FR-RBAC-006) role change, suspend/activate, and delete. All actions are recorded in audit,
/// and access to users of another tenant is closed with 404.
/// </summary>
public interface ITenantUserService
{
    Task<IReadOnlyList<StaffUser>> ListAsync(string tenantCode, CancellationToken cancellationToken = default);

    Task<StaffManagementResult> InviteAsync(
        StaffInviteCommand command,
        CancellationToken cancellationToken = default);

    Task<StaffManagementResult> ChangeRoleAsync(
        StaffRoleChangeCommand command,
        CancellationToken cancellationToken = default);

    Task<StaffManagementResult> SuspendAsync(
        StaffUserActionCommand command,
        CancellationToken cancellationToken = default);

    Task<StaffManagementResult> ActivateAsync(
        StaffUserActionCommand command,
        CancellationToken cancellationToken = default);

    Task<StaffManagementResult> DeleteAsync(
        StaffUserActionCommand command,
        CancellationToken cancellationToken = default);

    /// <summary> single-use.</summary>
    Task<StaffManagementResult> AcceptInviteAsync(
        string token,
        string password,
        CancellationToken cancellationToken = default);
}

public sealed record StaffInvitationTicket(
    Guid UserId,
    string TenantCode,
    DateTimeOffset ExpiresAt);

public sealed record StaffIssuedInvitation(string Token, StaffInvitationTicket Ticket);

/// <summary>
/// Single-use invitation token token itself is not stored, only its hash is kept.
/// Database implementation survives restarts; in-memory version is for demo/tests.
/// </summary>
public interface IStaffInvitationStore
{
    Task<StaffIssuedInvitation> IssueAsync(
        Guid userId,
        string tenantCode,
        TimeSpan lifetime,
        CancellationToken cancellationToken = default);

    Task<StaffInvitationTicket?> PeekAsync(string token, CancellationToken cancellationToken = default);

    Task<StaffInvitationTicket?> RedeemAsync(string token, CancellationToken cancellationToken = default);

    /// <summary>Revoke open user invitation (for example when account is deleted).</summary>
    Task RevokeForUserAsync(Guid userId, CancellationToken cancellationToken = default);
}

using Babimeh.Application.Auditing;
using Babimeh.Application.Identity;
using Babimeh.Domain.Identity;
using Microsoft.Extensions.Logging;

namespace Babimeh.Infrastructure.Identity;

/// <summary>
/// FR-ADM-007: tenant-less platform support/admin accounts. Invitations reuse the single-use
/// staff invitation store; every mutation is audited and revokes active sessions.
/// </summary>
public sealed partial class PlatformUserService(
    IStaffDirectory staff,
    IStaffPasswordHasher hasher,
    IStaffInvitationStore invitations,
    IStaffRefreshTokenService refreshTokens,
    IAuditLog audit,
    TimeProvider timeProvider,
    ILogger<PlatformUserService> logger) : IPlatformUserService
{
    public async Task<IReadOnlyList<StaffUser>> ListAsync(CancellationToken cancellationToken = default)
    {
        var users = await staff.ListAsync(cancellationToken).ConfigureAwait(false);
        return users
            .Where(user => user.TenantCode is null && StaffRoles.IsPlatformRole(user.Role))
            .OrderBy(user => user.DisplayName, StringComparer.Ordinal)
            .ToList();
    }

    public async Task<StaffManagementResult> InviteAsync(
        PlatformUserInviteCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var email = StaffUser.NormalizeEmail(command.Email);
        if (email.Length is 0 or > 254 || !email.Contains('@', StringComparison.Ordinal))
        {
            return StaffManagementResult.Fail(
                StaffManagementFailure.InvalidInput,
                "EMAIL_INVALID",
                "ایمیل کاربر معتبر نیست.");
        }

        var displayName = (command.DisplayName ?? string.Empty).Trim();
        if (displayName.Length is < 2 or > 200)
        {
            return StaffManagementResult.Fail(
                StaffManagementFailure.InvalidInput,
                "DISPLAY_NAME_INVALID",
                "نام نمایشی باید بین ۲ تا ۲۰۰ نویسه باشد.");
        }

        var role = (command.Role ?? string.Empty).Trim().ToLowerInvariant();
        if (!StaffRoles.IsPlatformRole(role))
        {
            return StaffManagementResult.Fail(
                StaffManagementFailure.InvalidInput,
                "ROLE_INVALID",
                "فقط نقش پشتیبانی یا مدیر پلتفرم قابل تخصیص است.");
        }

        if (await staff.FindByEmailAsync(email, cancellationToken).ConfigureAwait(false) is not null)
        {
            return StaffManagementResult.Fail(
                StaffManagementFailure.DuplicateEmail,
                "EMAIL_EXISTS",
                "کاربری با این ایمیل قبلاً ثبت شده است.");
        }

        var user = StaffUser.Create(
            email,
            displayName,
            hasher.Hash(Guid.NewGuid().ToString("N")),
            role,
            tenantCode: null,
            StaffUserStatus.Invited,
            createdAt: timeProvider.GetUtcNow());

        try
        {
            await staff.AddAsync(user, cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException)
        {
            return StaffManagementResult.Fail(
                StaffManagementFailure.DuplicateEmail,
                "EMAIL_EXISTS",
                "کاربری با این ایمیل قبلاً ثبت شده است.");
        }

        var issued = await invitations
            .IssueAsync(user.Id, string.Empty, TenantUserService.InvitationLifetime, cancellationToken)
            .ConfigureAwait(false);

        await RecordAuditAsync(
            "platform_user.invited",
            $"دعوت حساب پلتفرم «{user.DisplayName}» با نقش {StaffRoles.DisplayName(user.Role)} ثبت شد.",
            command.Actor,
            user.Id,
            cancellationToken).ConfigureAwait(false);
        LogChanged(logger, user.Email, "invited", command.Actor.Email);

        return StaffManagementResult.Ok(user, issued.Token, issued.Ticket.ExpiresAt);
    }

    public Task<StaffManagementResult> SuspendAsync(
        PlatformUserActionCommand command,
        CancellationToken cancellationToken = default) =>
        ChangeStateAsync(command, suspend: true, cancellationToken);

    public Task<StaffManagementResult> ActivateAsync(
        PlatformUserActionCommand command,
        CancellationToken cancellationToken = default) =>
        ChangeStateAsync(command, suspend: false, cancellationToken);

    public async Task<StaffManagementResult> DeleteAsync(
        PlatformUserActionCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var (user, failure) = await LoadAsync(command, cancellationToken).ConfigureAwait(false);
        if (failure is not null)
        {
            return failure;
        }

        if (!await staff.DeleteAsync(user!.Id, cancellationToken).ConfigureAwait(false))
        {
            return NotFound();
        }

        await invitations.RevokeForUserAsync(user.Id, cancellationToken).ConfigureAwait(false);
        await refreshTokens.RevokeAllForUserAsync(user.Id, cancellationToken).ConfigureAwait(false);

        await RecordAuditAsync(
            "platform_user.deleted",
            $"حساب پلتفرم «{user.DisplayName}» ({user.Email}) حذف شد.",
            command.Actor,
            user.Id,
            cancellationToken).ConfigureAwait(false);
        LogChanged(logger, user.Email, "deleted", command.Actor.Email);

        return StaffManagementResult.Ok(user);
    }

    private async Task<StaffManagementResult> ChangeStateAsync(
        PlatformUserActionCommand command,
        bool suspend,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var (loadedUser, failure) = await LoadAsync(command, cancellationToken).ConfigureAwait(false);
        if (failure is not null)
        {
            return failure;
        }

        var user = loadedUser!;
        if (suspend && user.Status == StaffUserStatus.Suspended)
        {
            return StaffManagementResult.Ok(user);
        }

        if (!suspend && user.Status != StaffUserStatus.Suspended)
        {
            return StaffManagementResult.Fail(
                StaffManagementFailure.InvalidState,
                "USER_NOT_SUSPENDED",
                "فقط حساب تعلیق‌شده قابل فعال‌سازی است؛ حساب دعوت‌شده باید دعوت را بپذیرد.");
        }

        if (suspend
            && user.IsActive
            && user.Role == StaffRoles.PlatformAdmin
            && await ActiveAdministratorCountAsync(cancellationToken).ConfigureAwait(false) <= 1)
        {
            return LastAdministrator();
        }

        if (user.TenantCode is not null)
        {
            return NotFound();
        }

        if (suspend)
        {
            user.Suspend();
        }
        else
        {
            user.Activate();
        }

        if (!await staff.UpdateAsync(user, cancellationToken).ConfigureAwait(false))
        {
            return NotFound();
        }

        await refreshTokens.RevokeAllForUserAsync(user.Id, cancellationToken).ConfigureAwait(false);

        var action = suspend ? "platform_user.suspended" : "platform_user.activated";
        var summary = suspend
            ? $"دسترسی حساب پلتفرم «{user.DisplayName}» تعلیق شد."
            : $"دسترسی حساب پلتفرم «{user.DisplayName}» فعال شد.";
        await RecordAuditAsync(action, summary, command.Actor, user.Id, cancellationToken)
            .ConfigureAwait(false);
        LogChanged(logger, user.Email, suspend ? "suspended" : "activated", command.Actor.Email);

        return StaffManagementResult.Ok(user);
    }

    private async Task<(StaffUser? User, StaffManagementResult? Failure)> LoadAsync(
        PlatformUserActionCommand command,
        CancellationToken cancellationToken)
    {
        var user = await staff.FindByIdAsync(command.UserId, cancellationToken).ConfigureAwait(false);
        if (user is null || user.TenantCode is not null || !StaffRoles.IsPlatformRole(user.Role))
        {
            return (null, NotFound());
        }

        if (user.Id == command.Actor.Id)
        {
            return (null, StaffManagementResult.Fail(
                StaffManagementFailure.Forbidden,
                "SELF_ACTION",
                "تغییر وضعیت حساب خودتان از این صفحه مجاز نیست."));
        }

        return (user, null);
    }

    private async Task<int> ActiveAdministratorCountAsync(CancellationToken cancellationToken)
    {
        var users = await ListAsync(cancellationToken).ConfigureAwait(false);
        return users.Count(user => user.IsActive && user.Role == StaffRoles.PlatformAdmin);
    }

    private Task RecordAuditAsync(
        string action,
        string summary,
        StaffActor actor,
        Guid entityId,
        CancellationToken cancellationToken) =>
        audit.RecordAsync(
            new AuditEntry(
                action,
                summary,
                TenantCode: null,
                ActorId: actor.Id,
                ActorEmail: actor.Email,
                EntityType: "platform_user",
                EntityId: entityId.ToString()),
            cancellationToken);

    private static StaffManagementResult LastAdministrator() =>
        StaffManagementResult.Fail(
            StaffManagementFailure.LastAdministrator,
            "LAST_PLATFORM_ADMIN",
            "تعلیق آخرین مدیر فعال پلتفرم مجاز نیست.");

    private static StaffManagementResult NotFound() =>
        StaffManagementResult.Fail(
            StaffManagementFailure.NotFound,
            "USER_NOT_FOUND",
            "حساب پلتفرم مورد نظر یافت نشد.");

    [LoggerMessage(EventId = 5070, Level = LogLevel.Information,
        Message = "Platform user {Email} changed: {Change} by {ActorEmail}.")]
    private static partial void LogChanged(ILogger logger, string email, string change, string? actorEmail);
}

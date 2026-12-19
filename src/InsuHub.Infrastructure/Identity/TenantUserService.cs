using InsuHub.Application.Auditing;
using InsuHub.Application.Billing;
using InsuHub.Application.Identity;
using InsuHub.Domain.Identity;
using Microsoft.Extensions.Logging;

namespace InsuHub.Infrastructure.Identity;

/// <summary>
/// Tenant user management (FR-TNT-002 FR-RBAC-006). single-use
///
/// tenant / / audit.
/// tenant 403 404.
/// </summary>
public sealed class TenantUserService(
    IStaffDirectory staff,
    IStaffPasswordHasher hasher,
    IStaffInvitationStore invitations,
    IStaffRefreshTokenService refreshTokens,
    ITenantSubscriptionStore subscriptions,
    ISubscriptionPlanStore subscriptionPlans,
    IAuditLog audit,
    TimeProvider timeProvider,
    IIssuerMembershipService memberships,
    ILogger<TenantUserService> logger) : ITenantUserService
{
    /// <summary> FR-RBAC-006.</summary>
    public static readonly TimeSpan InvitationLifetime = TimeSpan.FromHours(72);

    public const int MinimumPasswordLength = 10;

    public Task<IReadOnlyList<StaffUser>> ListAsync(
        string tenantCode,
        CancellationToken cancellationToken = default) =>
        staff.ListForTenantAsync(NormalizeTenant(tenantCode), cancellationToken);

    public async Task<StaffManagementResult> InviteAsync(
        StaffInviteCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var tenantCode = NormalizeTenant(command.TenantCode);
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
        if (!TenantStaffRoles.IsAssignable(role))
        {
            return StaffManagementResult.Fail(
                StaffManagementFailure.InvalidInput,
                "ROLE_INVALID",
                "نقش انتخاب‌شده برای کاربر کارگزاری مجاز نیست.");
        }

        if (await staff.FindByEmailAsync(email, cancellationToken).ConfigureAwait(false) is not null)
        {
            return StaffManagementResult.Fail(
                StaffManagementFailure.DuplicateEmail,
                "EMAIL_EXISTS",
                "کاربری با این ایمیل قبلاً ثبت شده است.");
        }

        var limitFailure = await CheckPlanUserLimitAsync(tenantCode, cancellationToken).ConfigureAwait(false);
        if (limitFailure is not null)
        {
            return limitFailure;
        }

        //.
        var user = StaffUser.Create(
            email,
            displayName,
            hasher.Hash(Guid.NewGuid().ToString("N")),
            role,
            tenantCode,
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

        // Doc 27 / R6: issuer and support users need a membership row per tenant they serve.
        if (string.Equals(role, StaffRoles.Support, StringComparison.Ordinal)
            || string.Equals(role, StaffRoles.IssuanceExpert, StringComparison.Ordinal)
            || string.Equals(role, StaffRoles.IssuanceSupervisor, StringComparison.Ordinal))
        {
            await memberships.AddAsync(user.Id, tenantCode, cancellationToken).ConfigureAwait(false);
        }

        var issued = await invitations
            .IssueAsync(user.Id, tenantCode, InvitationLifetime, cancellationToken)
            .ConfigureAwait(false);

        await RecordAuditAsync(
            user.TenantCode!,
            "staff.invited",
            $"دعوت کاربر «{user.DisplayName}» با نقش {StaffRoles.DisplayName(user.Role)} ثبت شد.",
            command.Actor,
            user.Id,
            cancellationToken).ConfigureAwait(false);

        LogInvited(logger, user.Email, tenantCode, command.Actor.Email);

        return StaffManagementResult.Ok(user, issued.Token, issued.Ticket.ExpiresAt);
    }

    /// <summary>
    /// (FR-BIZ-002/023):
    /// (+).
    /// </summary>
    private async Task<StaffManagementResult?> CheckPlanUserLimitAsync(
        string tenantCode,
        CancellationToken cancellationToken)
    {
        var subscription = await subscriptions.FindAsync(tenantCode, cancellationToken).ConfigureAwait(false);
        if (subscription is null)
        {
            return null;
        }

        var plan = await subscriptionPlans
            .FindAsync(subscription.PlanCode, cancellationToken)
            .ConfigureAwait(false);
        if (plan?.MaxUsers is not { } maxUsers)
        {
            return null;
        }

        var users = await staff.ListForTenantAsync(tenantCode, cancellationToken).ConfigureAwait(false);
        var occupiedSeats = users.Count(user => user.Status != StaffUserStatus.Suspended);
        if (occupiedSeats < maxUsers)
        {
            return null;
        }

        return StaffManagementResult.Fail(
            StaffManagementFailure.PlanLimitReached,
            "PLAN_USER_LIMIT",
            $"سقف کاربران پلن «{plan.Name}» ({maxUsers} نفر) تکمیل شده است؛ برای افزودن کاربر پلن را ارتقا دهید.");
    }

    public async Task<StaffManagementResult> ChangeRoleAsync(
        StaffRoleChangeCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var loaded = await LoadTargetAsync(
            command.TenantCode, command.UserId, command.Actor, cancellationToken)
            .ConfigureAwait(false);
        if (loaded.Failure is not null)
        {
            return loaded.Failure;
        }

        var user = loaded.User!;
        var role = (command.Role ?? string.Empty).Trim().ToLowerInvariant();
        if (!TenantStaffRoles.IsAssignable(role))
        {
            return StaffManagementResult.Fail(
                StaffManagementFailure.InvalidInput,
                "ROLE_INVALID",
                "نقش انتخاب‌شده برای کاربر کارگزاری مجاز نیست.");
        }

        if (string.Equals(user.Role, role, StringComparison.Ordinal))
        {
            return StaffManagementResult.Ok(user);
        }

        if (user.Role == StaffRoles.TenantAdmin
            && role != StaffRoles.TenantAdmin
            && await ActiveAdministratorCountAsync(user.TenantCode!, cancellationToken).ConfigureAwait(false) <= 1)
        {
            return StaffManagementResult.Fail(
                StaffManagementFailure.LastAdministrator,
                "LAST_TENANT_ADMIN",
                "تنزل نقش آخرین مدیر فعال کارگزاری مجاز نیست.");
        }

        user.ChangeRole(role);
        if (!await staff.UpdateAsync(user, cancellationToken).ConfigureAwait(false))
        {
            return NotFound();
        }

        await RecordAuditAsync(
            user.TenantCode!,
            "staff.role_changed",
            $"نقش کاربر «{user.DisplayName}» به {StaffRoles.DisplayName(role)} تغییر کرد.",
            command.Actor,
            user.Id,
            cancellationToken).ConfigureAwait(false);

        LogChanged(logger, user.Email, "role_changed", command.Actor.Email);
        return StaffManagementResult.Ok(user);
    }

    public async Task<StaffManagementResult> SuspendAsync(
        StaffUserActionCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var loaded = await LoadTargetAsync(
            command.TenantCode, command.UserId, command.Actor, cancellationToken)
            .ConfigureAwait(false);
        if (loaded.Failure is not null)
        {
            return loaded.Failure;
        }

        var user = loaded.User!;
        if (user.Status == StaffUserStatus.Suspended)
        {
            return StaffManagementResult.Ok(user);
        }

        if (user.Role == StaffRoles.TenantAdmin
            && await ActiveAdministratorCountAsync(user.TenantCode!, cancellationToken).ConfigureAwait(false) <= 1)
        {
            return StaffManagementResult.Fail(
                StaffManagementFailure.LastAdministrator,
                "LAST_TENANT_ADMIN",
                "تعلیق آخرین مدیر فعال کارگزاری مجاز نیست.");
        }

        user.Suspend();
        if (!await staff.UpdateAsync(user, cancellationToken).ConfigureAwait(false))
        {
            return NotFound();
        }

        await refreshTokens.RevokeAllForUserAsync(user.Id, cancellationToken).ConfigureAwait(false);

        await RecordAuditAsync(
            user.TenantCode!,
            "staff.suspended",
            $"دسترسی کاربر «{user.DisplayName}» تعلیق شد.",
            command.Actor,
            user.Id,
            cancellationToken).ConfigureAwait(false);

        LogChanged(logger, user.Email, "suspended", command.Actor.Email);
        return StaffManagementResult.Ok(user);
    }

    public async Task<StaffManagementResult> ActivateAsync(
        StaffUserActionCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var loaded = await LoadTargetAsync(
            command.TenantCode, command.UserId, command.Actor, cancellationToken)
            .ConfigureAwait(false);
        if (loaded.Failure is not null)
        {
            return loaded.Failure;
        }

        var user = loaded.User!;
        if (user.Status != StaffUserStatus.Suspended)
        {
            return StaffManagementResult.Fail(
                StaffManagementFailure.InvalidState,
                "USER_NOT_SUSPENDED",
                "فقط کاربر تعلیق‌شده قابل فعال‌سازی است؛ کاربر دعوت‌شده باید دعوت را بپذیرد.");
        }

        user.Activate();
        if (!await staff.UpdateAsync(user, cancellationToken).ConfigureAwait(false))
        {
            return NotFound();
        }

        await RecordAuditAsync(
            user.TenantCode!,
            "staff.activated",
            $"دسترسی کاربر «{user.DisplayName}» فعال شد.",
            command.Actor,
            user.Id,
            cancellationToken).ConfigureAwait(false);

        LogChanged(logger, user.Email, "activated", command.Actor.Email);
        return StaffManagementResult.Ok(user);
    }

    public async Task<StaffManagementResult> DeleteAsync(
        StaffUserActionCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var loaded = await LoadTargetAsync(
            command.TenantCode, command.UserId, command.Actor, cancellationToken)
            .ConfigureAwait(false);
        if (loaded.Failure is not null)
        {
            return loaded.Failure;
        }

        var user = loaded.User!;
        if (user.Role == StaffRoles.TenantAdmin
            && user.IsActive
            && await ActiveAdministratorCountAsync(user.TenantCode!, cancellationToken).ConfigureAwait(false) <= 1)
        {
            return StaffManagementResult.Fail(
                StaffManagementFailure.LastAdministrator,
                "LAST_TENANT_ADMIN",
                "حذف آخرین مدیر فعال کارگزاری مجاز نیست.");
        }

        if (!await staff.DeleteAsync(user.Id, cancellationToken).ConfigureAwait(false))
        {
            return NotFound();
        }

        await invitations.RevokeForUserAsync(user.Id, cancellationToken).ConfigureAwait(false);
        await refreshTokens.RevokeAllForUserAsync(user.Id, cancellationToken).ConfigureAwait(false);

        await RecordAuditAsync(
            user.TenantCode!,
            "staff.deleted",
            $"کاربر «{user.DisplayName}» ({user.Email}) حذف شد.",
            command.Actor,
            user.Id,
            cancellationToken).ConfigureAwait(false);

        LogChanged(logger, user.Email, "deleted", command.Actor.Email);
        return StaffManagementResult.Ok(user);
    }

    public async Task<StaffManagementResult> AcceptInviteAsync(
        string token,
        string password,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(password) || password.Length < MinimumPasswordLength)
        {
            return StaffManagementResult.Fail(
                StaffManagementFailure.InvalidInput,
                "PASSWORD_WEAK",
                $"رمز عبور باید حداقل {MinimumPasswordLength} نویسه و شامل حرف و رقم باشد.");
        }

        if (!password.Any(char.IsLetter) || !password.Any(char.IsDigit))
        {
            return StaffManagementResult.Fail(
                StaffManagementFailure.InvalidInput,
                "PASSWORD_WEAK",
                "رمز عبور باید حداقل یک حرف و یک رقم داشته باشد.");
        }

        var ticket = await invitations.PeekAsync(token, cancellationToken).ConfigureAwait(false);
        if (ticket is null)
        {
            return InviteInvalid();
        }

        var user = await staff.FindByIdAsync(ticket.UserId, cancellationToken).ConfigureAwait(false);
        if (user is null
            || user.Status != StaffUserStatus.Invited
            || !string.Equals(user.TenantCode ?? string.Empty, ticket.TenantCode, StringComparison.Ordinal))
        {
            return InviteInvalid();
        }

        // peek redeem.
        if (await invitations.RedeemAsync(token, cancellationToken).ConfigureAwait(false) is null)
        {
            return InviteInvalid();
        }

        user.AcceptInvitation(hasher.Hash(password));
        if (!await staff.UpdateAsync(user, cancellationToken).ConfigureAwait(false))
        {
            return InviteInvalid();
        }

        await RecordAuditAsync(
            user.TenantCode!,
            "staff.invite_accepted",
            $"کاربر «{user.DisplayName}» دعوت را پذیرفت و حساب فعال شد.",
            new StaffActor(user.Id, user.DisplayName, user.Email),
            user.Id,
            cancellationToken).ConfigureAwait(false);

        LogChanged(logger, user.Email, "invite_accepted", user.Email);
        return StaffManagementResult.Ok(user);
    }

    private async Task<(StaffUser? User, StaffManagementResult? Failure)> LoadTargetAsync(
        string tenantCode,
        Guid userId,
        StaffActor actor,
        CancellationToken cancellationToken)
    {
        var normalized = NormalizeTenant(tenantCode);
        var user = await staff.FindByIdAsync(userId, cancellationToken).ConfigureAwait(false);
        if (user is null || !string.Equals(user.TenantCode, normalized, StringComparison.Ordinal))
        {
            return (null, NotFound());
        }

        if (user.Id == actor.Id)
        {
            return (null, StaffManagementResult.Fail(
                StaffManagementFailure.Forbidden,
                "SELF_ACTION_FORBIDDEN",
                "تغییر نقش، تعلیق یا حذف حساب خودتان از این مسیر مجاز نیست."));
        }

        if (StaffRoles.IsPlatformRole(user.Role))
        {
            return (null, StaffManagementResult.Fail(
                StaffManagementFailure.Forbidden,
                "PLATFORM_ROLE_FORBIDDEN",
                "کاربران سطح پلتفرم فقط از پنل مدیر کل مدیریت می‌شوند."));
        }

        return (user, null);
    }

    private async Task<int> ActiveAdministratorCountAsync(
        string tenantCode,
        CancellationToken cancellationToken)
    {
        var users = await staff.ListForTenantAsync(tenantCode, cancellationToken).ConfigureAwait(false);
        return users.Count(user => user.Role == StaffRoles.TenantAdmin && user.IsActive);
    }

    private Task RecordAuditAsync(
        string tenantCode,
        string action,
        string summary,
        StaffActor actor,
        Guid entityId,
        CancellationToken cancellationToken) =>
        audit.RecordAsync(
            new AuditEntry(
                action,
                summary,
                TenantCode: tenantCode,
                ActorId: actor.Id,
                ActorEmail: actor.Email,
                EntityType: "staff_user",
                EntityId: entityId.ToString()),
            cancellationToken);

    private static StaffManagementResult NotFound() =>
        StaffManagementResult.Fail(
            StaffManagementFailure.NotFound,
            "USER_NOT_FOUND",
            "کاربر مورد نظر در این کارگزاری یافت نشد.");

    private static StaffManagementResult InviteInvalid() =>
        StaffManagementResult.Fail(
            StaffManagementFailure.InviteInvalid,
            "INVITE_INVALID",
            "لینک دعوت معتبر نیست یا منقضی شده است؛ از مدیر کارگزاری لینک تازه بگیرید.");

    private static string NormalizeTenant(string tenantCode) =>
        (tenantCode ?? string.Empty).Trim().ToLowerInvariant();

    private static void LogInvited(
        ILogger logger,
        string email,
        string tenantCode,
        string? actorEmail) =>
        LoggerMessage.Define<string, string, string?>(
            LogLevel.Information,
            new EventId(5060, "StaffInvited"),
            "Staff user {Email} invited to tenant {TenantCode} by {ActorEmail}.")(
            logger, email, tenantCode, actorEmail, null);

    private static void LogChanged(
        ILogger logger,
        string email,
        string action,
        string? actorEmail) =>
        LoggerMessage.Define<string, string, string?>(
            LogLevel.Information,
            new EventId(5061, "StaffUserChanged"),
            "Staff user {Email} {Action} by {ActorEmail}.")(
            logger, email, action, actorEmail, null);
}

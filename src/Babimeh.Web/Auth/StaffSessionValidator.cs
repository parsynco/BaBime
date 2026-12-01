using System.Security.Claims;
using Babimeh.Application.Identity;
using Babimeh.Domain.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.Options;

namespace Babimeh.Web.Auth;

/// <summary>
/// FR-AUTH-005:.
/// /
///.:
///.
/// </summary>
public static class StaffSessionValidator
{
    public static async Task ValidateAsync(CookieValidatePrincipalContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var idValue = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(idValue, out var userId))
        {
            await SignOutAsync(context).ConfigureAwait(false);
            return;
        }

        var directory = context.HttpContext.RequestServices.GetRequiredService<IStaffDirectory>();
        var user = await directory
            .FindByIdAsync(userId, context.HttpContext.RequestAborted)
            .ConfigureAwait(false);

        if (user is null || !user.IsActive)
        {
            await SignOutAsync(context).ConfigureAwait(false);
            return;
        }

        var principal = context.Principal!;
        var principalTotpRequired = HasFlag(principal, StaffClaims.TotpRequired);
        var principalEnrollmentRequired = HasFlag(principal, StaffClaims.MfaEnrollmentRequired);
        var principalMfaVerified = HasFlag(principal, StaffClaims.MfaVerified);
        var mfa = context.HttpContext.RequestServices.GetRequiredService<IOptions<StaffMfaOptions>>().Value;
        var enrollmentRequired = mfa.RequirePlatformAdminTotp
            && user.Role == StaffRoles.PlatformAdmin
            && !user.IsTotpEnabled;
        var totpRequired = !enrollmentRequired
            && user.IsTotpEnabled
            && !principalMfaVerified;
        var mfaVerified = user.IsTotpEnabled
            && principalMfaVerified
            && !enrollmentRequired
            && !totpRequired;
        var changed =
            !string.Equals(principal.FindFirstValue(StaffClaims.Role), user.Role, StringComparison.Ordinal)
            || !string.Equals(principal.FindFirstValue(StaffClaims.DisplayName), user.DisplayName, StringComparison.Ordinal)
            || !string.Equals(principal.FindFirstValue(StaffClaims.TenantCode), user.TenantCode, StringComparison.Ordinal)
            || principalTotpRequired != totpRequired
            || principalEnrollmentRequired != enrollmentRequired
            || (user.IsTotpEnabled && principalMfaVerified != mfaVerified);

        if (changed)
        {
            context.ReplacePrincipal(StaffClaims.Create(
                user,
                totpRequired,
                enrollmentRequired,
                mfaVerified));
            context.ShouldRenew = true;
        }
    }

    private static bool HasFlag(ClaimsPrincipal principal, string claimType) =>
        string.Equals(principal.FindFirstValue(claimType), "true", StringComparison.Ordinal);

    private static async Task SignOutAsync(CookieValidatePrincipalContext context)
    {
        context.RejectPrincipal();
        await context.HttpContext
            .SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme)
            .ConfigureAwait(false);
    }
}

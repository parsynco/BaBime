using System.Security.Claims;
using InsuHub.Domain.Identity;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace InsuHub.Web.Auth;

public static class StaffClaims
{
    public const string DisplayName = "display_name";
    public const string TenantCode = "tenant_code";
    public const string Role = "role";
    public const string TotpRequired = "totp_required";
    public const string MfaEnrollmentRequired = "mfa_enrollment_required";
    public const string MfaVerified = "mfa_verified";

    public static ClaimsPrincipal Create(
        StaffUser user,
        bool totpRequired = false,
        bool mfaEnrollmentRequired = false,
        bool mfaVerified = false)
    {
        ArgumentNullException.ThrowIfNull(user);

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.Email),
            new(ClaimTypes.Email, user.Email),
            new(ClaimTypes.Role, user.Role),
            new(DisplayName, user.DisplayName),
            new(Role, user.Role),
        };

        if (user.TenantCode is { Length: > 0 } tenantCode)
        {
            claims.Add(new Claim(TenantCode, tenantCode));
        }

        if (totpRequired)
        {
            claims.Add(new Claim(TotpRequired, "true"));
        }

        if (mfaEnrollmentRequired)
        {
            claims.Add(new Claim(MfaEnrollmentRequired, "true"));
        }

        if (mfaVerified)
        {
            claims.Add(new Claim(MfaVerified, "true"));
        }

        return new ClaimsPrincipal(new ClaimsIdentity(
            claims,
            CookieAuthenticationDefaults.AuthenticationScheme));
    }
}

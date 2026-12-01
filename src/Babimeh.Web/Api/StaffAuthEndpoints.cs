using Babimeh.Application.Auditing;
using Babimeh.Application.Identity;
using Babimeh.Web.Auth;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.Options;

namespace Babimeh.Web.Api;

/// <summary>Staff refresh-token rotation and revocation (FR-AUTH-003).</summary>
public static class StaffAuthEndpoints
{
    public static IEndpointRouteBuilder MapStaffAuthEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var staffAuth = app.MapGroup("/api/v1/auth/staff").AllowAnonymous();

        staffAuth.MapPost("/refresh", async (
            HttpContext http,
            IStaffRefreshTokenService refreshTokens,
            IAuditLog audit,
            IOptions<StaffMfaOptions> mfaOptions,
            CancellationToken ct) =>
        {
            var token = StaffRefreshCookies.Read(http);
            if (token is null)
            {
                return Invalid(http, "STAFF_REFRESH_INVALID", "نشست معتبر نیست.");
            }

            var result = await refreshTokens.RotateAsync(token, ct);
            if (!result.Succeeded || result.User is null || result.Token is null || result.ExpiresAt is null)
            {
                StaffRefreshCookies.Clear(http);
                return Invalid(http, result.ErrorCode, result.ErrorMessage);
            }

            var user = result.User;
            var mfa = mfaOptions.Value;
            if (user.IsTotpEnabled
                || (mfa.RequirePlatformAdminTotp
                    && user.Role == Babimeh.Domain.Identity.StaffRoles.PlatformAdmin
                    && !user.IsTotpEnabled))
            {
                StaffRefreshCookies.Clear(http);
                return MfaRequired(http, user.IsTotpEnabled);
            }

            await http.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                StaffClaims.Create(user),
                new AuthenticationProperties
                {
                    IsPersistent = true,
                    ExpiresUtc = DateTimeOffset.UtcNow.AddHours(8),
                });

            StaffRefreshCookies.Append(http, new StaffRefreshTokenIssue(result.Token, result.ExpiresAt.Value));

            await audit.RecordAsync(
                new AuditEntry(
                    "staff.refresh.rotated",
                    "نشست کارکنان با Refresh Token چرخید.",
                    TenantCode: user.TenantCode,
                    ActorId: user.Id,
                    ActorEmail: user.Email,
                    EntityType: "staff_user",
                    EntityId: user.Id.ToString(),
                    IpAddress: http.Connection.RemoteIpAddress?.ToString()),
                ct);

            return Results.Ok(new
            {
                data = new
                {
                    expiresAt = result.ExpiresAt,
                    user = new
                    {
                        id = user.Id,
                        email = user.Email,
                        displayName = user.DisplayName,
                        role = user.Role,
                        tenantCode = user.TenantCode,
                    },
                },
            });
        });

        staffAuth.MapPost("/logout", async (
            HttpContext http,
            IStaffRefreshTokenService refreshTokens,
            IAuditLog audit,
            CancellationToken ct) =>
        {
            var token = StaffRefreshCookies.Read(http);
            if (token is not null)
            {
                await refreshTokens.RevokeAsync(token, ct);
            }

            await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            StaffRefreshCookies.Clear(http);

            await audit.RecordAsync(
                new AuditEntry(
                    "staff.logout",
                    "خروج از پنل مدیریت",
                    IpAddress: http.Connection.RemoteIpAddress?.ToString()),
                ct);

            return Results.Ok(new { data = new { loggedOut = true } });
        });

        return app;
    }

    private static IResult MfaRequired(HttpContext http, bool totpEnabled)
    {
        http.Response.Headers.CacheControl = "no-store";
        return Results.Json(
            new
            {
                error = new
                {
                    code = totpEnabled ? "MFA_REQUIRED" : "MFA_ENROLLMENT_REQUIRED",
                    message = totpEnabled
                        ? "برای ادامه، کد تأیید دو مرحله‌ای را وارد کنید."
                        : "برای ادامه، ورود دو مرحله‌ای را فعال کنید.",
                },
            },
            statusCode: StatusCodes.Status403Forbidden);
    }

    private static IResult Invalid(HttpContext http, string? code, string? message)
    {
        http.Response.Headers.CacheControl = "no-store";
        return Results.Json(
            new
            {
                error = new
                {
                    code = code ?? "STAFF_REFRESH_INVALID",
                    message = message ?? "نشست معتبر نیست.",
                },
            },
            statusCode: StatusCodes.Status401Unauthorized);
    }
}

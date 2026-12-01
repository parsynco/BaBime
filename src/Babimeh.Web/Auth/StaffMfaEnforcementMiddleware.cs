using System.Security.Claims;

namespace Babimeh.Web.Auth;

/// <summary>
/// Keeps platform admins inside the TOTP enrollment or challenge flow until MFA is complete.
/// The gate is claim-based so it does not add a staff-directory lookup to every request.
/// </summary>
public sealed class StaffMfaEnforcementMiddleware(RequestDelegate next)
{
    private static readonly PathString SecurityPath = "/admin/security";
    private static readonly PathString LogoutPath = "/admin/logout";
    private static readonly PathString TotpPath = "/admin/login/totp";

    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.User.Identity?.IsAuthenticated != true)
        {
            await next(context).ConfigureAwait(false);
            return;
        }

        var enrollmentRequired = HasFlag(context.User, StaffClaims.MfaEnrollmentRequired);
        var totpRequired = !enrollmentRequired && HasFlag(context.User, StaffClaims.TotpRequired);
        if (!enrollmentRequired && !totpRequired)
        {
            await next(context).ConfigureAwait(false);
            return;
        }

        var path = context.Request.Path;
        var allowed = path.StartsWithSegments(LogoutPath)
            || IsStaticAsset(path)
            || (enrollmentRequired
                ? path.StartsWithSegments(SecurityPath)
                : path.StartsWithSegments(TotpPath));
        if (allowed)
        {
            await next(context).ConfigureAwait(false);
            return;
        }

        if (path.StartsWithSegments("/api"))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            context.Response.ContentType = "application/json; charset=utf-8";
            await context.Response.WriteAsJsonAsync(
                new
                {
                    error = new
                    {
                        code = enrollmentRequired ? "MFA_ENROLLMENT_REQUIRED" : "MFA_REQUIRED",
                        message = enrollmentRequired
                            ? "برای ادامه، ورود دو مرحله‌ای را فعال کنید."
                            : "برای ادامه، کد تأیید دو مرحله‌ای را وارد کنید.",
                    },
                },
                context.RequestAborted).ConfigureAwait(false);
            return;
        }

        context.Response.Redirect(enrollmentRequired
            ? "/admin/security?required=1"
            : "/admin/login/totp");
    }

    private static bool HasFlag(ClaimsPrincipal principal, string claimType) =>
        string.Equals(principal.FindFirstValue(claimType), "true", StringComparison.Ordinal);

    private static bool IsStaticAsset(PathString path) =>
        path.StartsWithSegments("/css")
        || path.StartsWithSegments("/js")
        || path.StartsWithSegments("/lib")
        || path.StartsWithSegments("/images")
        || path.StartsWithSegments("/fonts")
        || path.StartsWithSegments("/_framework")
        || path.StartsWithSegments("/favicon.ico");
}

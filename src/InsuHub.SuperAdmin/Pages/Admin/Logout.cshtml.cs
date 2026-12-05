using InsuHub.Application.Auditing;
using InsuHub.Application.Identity;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Logging;

namespace InsuHub.SuperAdmin.Pages.Admin;

[Authorize]
public sealed partial class LogoutModel(
    IAuditLog audit,
    IStaffRefreshTokenService refreshTokens,
    ILogger<LogoutModel> logger) : PageModel
{
    public IActionResult OnGet() => RedirectToPage("/Admin/Index");

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        var tenantCode = User.FindFirst(StaffClaims.TenantCode)?.Value;
        var email = User.Identity?.Name;
        Guid? actorId = Guid.TryParse(
            User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value,
            out var id)
            ? id
            : null;

        if (StaffRefreshCookies.Read(HttpContext) is { } refreshToken)
        {
            await refreshTokens.RevokeAsync(refreshToken, cancellationToken);
            StaffRefreshCookies.Clear(HttpContext);
        }

        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);

        try
        {
            await audit.RecordAsync(
                new AuditEntry(
                    "staff.logout",
                    "خروج از پنل مدیریت",
                    TenantCode: tenantCode,
                    ActorId: actorId,
                    ActorEmail: email,
                    EntityType: "staff_user",
                    EntityId: actorId?.ToString(),
                    IpAddress: HttpContext.Connection.RemoteIpAddress?.ToString()),
                cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogAuditFailure(logger, ex);
        }

        return RedirectToPage("/Admin/Login");
    }

    [LoggerMessage(
        EventId = 1002,
        Level = LogLevel.Error,
        Message = "Could not record staff logout audit event.")]
    private static partial void LogAuditFailure(ILogger logger, Exception exception);
}

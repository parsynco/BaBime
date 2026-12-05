using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using InsuHub.Application.Auditing;
using InsuHub.Application.Identity;
using InsuHub.Domain.Identity;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Logging;

namespace InsuHub.SuperAdmin.Pages.Admin;

[AllowAnonymous]
public sealed partial class LoginTotpModel(
    IStaffDirectory staff,
    IStaffTotpService totp,
    IStaffLoginThrottle throttle,
    IStaffRefreshTokenService refreshTokens,
    IDataProtectionProvider dataProtection,
    IAuditLog audit,
    ILogger<LoginTotpModel> logger) : PageModel
{
    [BindProperty]
    public TotpInput Input { get; set; } = new();

    public IActionResult OnGet()
    {
        ViewData["Title"] = "کد تأیید دو مرحله‌ای | InsuHub";
        var pending = StaffPendingLoginCookie.Read(HttpContext);
        return pending is { TotpRequired: true } ? Page() : RedirectToPage("/Admin/Login");
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        ViewData["Title"] = "کد تأیید دو مرحله‌ای | InsuHub";
        var pending = StaffPendingLoginCookie.Read(HttpContext);
        if (pending is not { TotpRequired: true })
        {
            ModelState.AddModelError(string.Empty, "نشست ورود منقضی شده است. دوباره وارد شوید.");
            return Page();
        }

        if (!ModelState.IsValid) return Page();

        var user = await staff.FindByIdAsync(pending.UserId, cancellationToken);
        if (user is null || !user.IsActive || !user.IsTotpEnabled)
        {
            StaffPendingLoginCookie.Clear(HttpContext);
            ModelState.AddModelError(string.Empty, "ورود دو مرحله‌ای برای این حساب در دسترس نیست.");
            return Page();
        }

        if (await throttle.IsLockedAsync(user.Email, cancellationToken))
        {
            ModelState.AddModelError(string.Empty, "تعداد تلاش‌های ناموفق زیاد است؛ چند دقیقه بعد دوباره تلاش کنید.");
            return Page();
        }

        var code = Input.Code.Trim();
        var validTotp = totp.VerifyCode(user.TotpSecret, code, DateTimeOffset.UtcNow);
        var recoveryHash = totp.HashRecoveryCode(user.Id, code);
        var validRecovery = !validTotp && user.ConsumeRecoveryCode(recoveryHash);
        if (!validTotp && !validRecovery)
        {
            await throttle.RecordFailureAsync(user.Email, HttpContext.Connection.RemoteIpAddress?.ToString(), cancellationToken);
            ModelState.AddModelError(string.Empty, "کد تأیید یا کد بازیابی نادرست است.");
            await RecordAuditAsync("staff.login.totp_failed", "کد TOTP نامعتبر بود", user.TenantCode, user.Id, user.Email, cancellationToken);
            return Page();
        }

        if (validRecovery && !await staff.UpdateAsync(user, cancellationToken))
        {
            ModelState.AddModelError(string.Empty, "مصرف کد بازیابی ممکن نشد. دوباره تلاش کنید.");
            return Page();
        }

        await throttle.ResetAsync(user.Email, cancellationToken);
        await HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            StaffClaims.Create(user, mfaVerified: true),
            new AuthenticationProperties
            {
                IsPersistent = pending.RememberMe,
                ExpiresUtc = DateTimeOffset.UtcNow.AddHours(pending.RememberMe ? 24 : 8),
            });
        await staff.UpdateLastLoginAsync(user.Id, DateTimeOffset.UtcNow, cancellationToken);
        var refresh = await refreshTokens.IssueAsync(user, cancellationToken);
        StaffRefreshCookies.Append(HttpContext, refresh);
        SetTrustedDevice(user.Id, pending.RememberMe);
        StaffPendingLoginCookie.Clear(HttpContext);
        await RecordAuditAsync(
            validRecovery ? "staff.login.recovery_used" : "staff.login.totp_verified",
            validRecovery ? "ورود با کد بازیابی TOTP" : "ورود با کد TOTP تأیید شد",
            user.TenantCode,
            user.Id,
            user.Email,
            cancellationToken);
        await RecordAuditAsync("staff.login.succeeded", "ورود موفق به پنل مدیریت", user.TenantCode, user.Id, user.Email, cancellationToken);

        return Url.IsLocalUrl(pending.ReturnUrl) ? LocalRedirect(pending.ReturnUrl!) : RedirectToPage("/Admin/Index");
    }

    private void SetTrustedDevice(Guid userId, bool rememberMe)
    {
        var payload = new LoginModel.DeviceCookie(userId, DateTimeOffset.UtcNow.AddDays(rememberMe ? 30 : 1));
        var json = JsonSerializer.Serialize(payload);
        var protectedValue = dataProtection.CreateProtector("InsuHub.Staff.DeviceTrust.v1").Protect(json);
        Response.Cookies.Append(LoginModel.DeviceCookieName, protectedValue, new CookieOptions
        {
            HttpOnly = true,
            Secure = Request.IsHttps,
            SameSite = SameSiteMode.Lax,
            IsEssential = true,
            Expires = payload.ExpiresAt,
        });
    }

    private async Task RecordAuditAsync(string action, string summary, string? tenantCode, Guid? actorId, string? actorEmail, CancellationToken cancellationToken)
    {
        try
        {
            await audit.RecordAsync(new AuditEntry(
                action,
                summary,
                TenantCode: tenantCode,
                ActorId: actorId,
                ActorEmail: actorEmail,
                EntityType: "staff_user",
                EntityId: actorId?.ToString(),
                IpAddress: HttpContext.Connection.RemoteIpAddress?.ToString()), cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogAuditFailure(logger, action, ex);
        }
    }

    [LoggerMessage(EventId = 1003, Level = LogLevel.Error, Message = "Could not record staff TOTP audit event {Action}.")]
    private static partial void LogAuditFailure(ILogger logger, string action, Exception exception);

    public sealed class TotpInput
    {
        [Required(ErrorMessage = "کد تأیید را وارد کنید.")]
        [StringLength(20, MinimumLength = 6, ErrorMessage = "کد تأیید یا کد بازیابی را کامل وارد کنید.")]
        public string Code { get; set; } = string.Empty;
    }
}

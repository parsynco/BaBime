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
public sealed partial class LoginOtpModel(
    IStaffDirectory staff,
    IStaffDeviceOtpService deviceOtp,
    IStaffRefreshTokenService refreshTokens,
    IDataProtectionProvider dataProtection,
    IAuditLog audit,
    ILogger<LoginOtpModel> logger) : PageModel
{
    [BindProperty]
    public OtpInput Input { get; set; } = new();

    public IActionResult OnGet()
    {
        ViewData["Title"] = "تأیید دستگاه جدید | InsuHub";
        var pending = StaffPendingLoginCookie.Read(HttpContext);
        if (pending is null) return RedirectToPage("/Admin/Login");
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        ViewData["Title"] = "تأیید دستگاه جدید | InsuHub";
        var pending = StaffPendingLoginCookie.Read(HttpContext);
        if (pending is null)
        {
            ModelState.AddModelError(string.Empty, "نشست ورود منقضی شده است. دوباره وارد شوید.");
            return Page();
        }

        if (!ModelState.IsValid) return Page();

        var verify = await deviceOtp.VerifyAsync(pending.ChallengeId, pending.UserId, Input.Code, cancellationToken);
        if (!verify.Succeeded)
        {
            ModelState.AddModelError(string.Empty, verify.ErrorMessage ?? "کد تأیید نامعتبر است.");
            return Page();
        }

        var user = await staff.FindByIdAsync(pending.UserId, cancellationToken);
        if (user is null || !user.IsActive)
        {
            StaffPendingLoginCookie.Clear(HttpContext);
            ModelState.AddModelError(string.Empty, "حساب کاربری در دسترس نیست.");
            return Page();
        }

        await HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            StaffClaims.Create(user),
            new AuthenticationProperties { IsPersistent = pending.RememberMe, ExpiresUtc = DateTimeOffset.UtcNow.AddHours(pending.RememberMe ? 24 : 8) });
        await staff.UpdateLastLoginAsync(user.Id, DateTimeOffset.UtcNow, cancellationToken);
        var refresh = await refreshTokens.IssueAsync(user, cancellationToken);
        StaffRefreshCookies.Append(HttpContext, refresh);
        SetTrustedDevice(user.Id, pending.RememberMe);
        StaffPendingLoginCookie.Clear(HttpContext);
        await RecordAuditAsync("staff.login.otp_verified", "ورود دستگاه جدید با OTP تأیید شد", user.TenantCode, user.Id, user.Email, cancellationToken);
        await RecordAuditAsync("staff.login.succeeded", "ورود موفق به پنل مدیریت", user.TenantCode, user.Id, user.Email, cancellationToken);

        return Url.IsLocalUrl(pending.ReturnUrl) ? LocalRedirect(pending.ReturnUrl!) : Redirect(StaffRedirects.ForRole(user.Role));
    }

    private void SetTrustedDevice(Guid userId, bool rememberMe)
    {
        var payload = new LoginModel.DeviceCookie(userId, DateTimeOffset.UtcNow.AddDays(rememberMe ? 30 : 1));
        var json = JsonSerializer.Serialize(payload);
        var protectedValue = dataProtection.CreateProtector("InsuHub.Staff.DeviceTrust.v1").Protect(json);
        Response.Cookies.Append(LoginModel.DeviceCookieName, protectedValue, new CookieOptions { HttpOnly = true, Secure = Request.IsHttps, SameSite = SameSiteMode.Lax, IsEssential = true, Expires = payload.ExpiresAt });
    }

    private async Task RecordAuditAsync(string action, string summary, string? tenantCode, Guid? actorId, string? actorEmail, CancellationToken cancellationToken)
    {
        try { await audit.RecordAsync(new AuditEntry(action, summary, TenantCode: tenantCode, ActorId: actorId, ActorEmail: actorEmail, EntityType: "staff_user", EntityId: actorId?.ToString(), IpAddress: HttpContext.Connection.RemoteIpAddress?.ToString()), cancellationToken); }
        catch (Exception ex) when (ex is not OperationCanceledException) { LogAuditFailure(logger, action, ex); }
    }

    [LoggerMessage(EventId = 1002, Level = LogLevel.Error, Message = "Could not record staff OTP audit event {Action}.")]
    private static partial void LogAuditFailure(ILogger logger, string action, Exception exception);

    public sealed class OtpInput
    {
        [Required(ErrorMessage = "کد تأیید را وارد کنید.")]
        [RegularExpression("^[0-9]{5}$", ErrorMessage = "کد تأیید باید ۵ رقم باشد.")]
        public string Code { get; set; } = string.Empty;
    }
}

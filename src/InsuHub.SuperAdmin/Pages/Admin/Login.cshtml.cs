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
using Microsoft.Extensions.Options;

namespace InsuHub.SuperAdmin.Pages.Admin;

[AllowAnonymous]
public sealed partial class LoginModel(
    IStaffDirectory staff,
    IStaffPasswordHasher hasher,
    IStaffDeviceOtpService deviceOtp,
    IStaffLoginThrottle throttle,
    IStaffRefreshTokenService refreshTokens,
    IDataProtectionProvider dataProtection,
    IAuditLog audit,
    IOptions<StaffMfaOptions> mfaOptions,
    IOptions<PlatformSsoOptions> ssoOptions,
    ILogger<LoginModel> logger) : PageModel
{
    internal const string DeviceCookieName = "insuhub.staff.device";
    private const string DevicePurpose = "InsuHub.Staff.DeviceTrust.v1";

    public bool SsoEnabled => ssoOptions.Value.Enabled;

    public string SsoDisplayName => ssoOptions.Value.DisplayName;

    public bool SsoError { get; private set; }

    [BindProperty]
    public LoginInput Input { get; set; } = new();

    [BindProperty(SupportsGet = true)]
    public string? ReturnUrl { get; set; }

    public IActionResult OnGet()
    {
        ViewData["Title"] = "ورود به پنل مدیریت | InsuHub";
        SsoError = string.Equals(Request.Query["sso_error"], "1", StringComparison.Ordinal);
        return User.Identity?.IsAuthenticated == true ? RedirectToPage("/Admin/Index") : Page();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        ViewData["Title"] = "ورود به پنل مدیریت | InsuHub";
        SsoError = string.Equals(Request.Query["sso_error"], "1", StringComparison.Ordinal);
        if (!ModelState.IsValid) return Page();

        var email = StaffUser.NormalizeEmail(Input.Email);
        if (await throttle.IsLockedAsync(email, cancellationToken))
        {
            ModelState.AddModelError(string.Empty, "تعداد تلاش‌های ناموفق زیاد است؛ چند دقیقه بعد دوباره تلاش کنید.");
            await RecordAuditAsync("staff.login.locked", "ورود به دلیل قفل موقت تلاش ناموفق مسدود شد", null, null, email, cancellationToken);
            return Page();
        }

        var user = await staff.FindByEmailAsync(email, cancellationToken);
        var valid = user is not null && user.IsActive && hasher.Verify(user.PasswordHash, Input.Password);

        if (!valid || user is null)
        {
            await throttle.RecordFailureAsync(email, HttpContext.Connection.RemoteIpAddress?.ToString(), cancellationToken);
            ModelState.AddModelError(string.Empty, "ایمیل یا رمز عبور نادرست است. اگر حساب شما غیرفعال شده، با مدیر پلتفرم تماس بگیرید.");
            await RecordAuditAsync("staff.login.failed", "تلاش ناموفق برای ورود به پنل مدیریت", user?.TenantCode, user?.Id, email, cancellationToken);
            return Page();
        }

        await throttle.ResetAsync(email, cancellationToken);

        // Migrate legacy password hashes (e.g. PBKDF2 v1) to Argon2id (NFR-SEC-002).
        if (hasher.NeedsRehash(user.PasswordHash))
        {
            user.ResetPassword(hasher.Hash(Input.Password));
            await staff.UpdateAsync(user, cancellationToken);
        }

        if (mfaOptions.Value.RequirePlatformAdminTotp
            && user.Role == StaffRoles.PlatformAdmin
            && !user.IsTotpEnabled)
        {
            await SignInUserAsync(user, Input.RememberMe, cancellationToken, mfaEnrollmentRequired: true);
            return RedirectToPage("/Admin/Security", new { required = 1 });
        }

        if (user.IsTotpEnabled)
        {
            StaffPendingLoginCookie.Set(HttpContext, new StaffPendingLogin(
                string.Empty,
                user.Id,
                Input.RememberMe,
                ReturnUrl,
                DateTimeOffset.UtcNow.AddMinutes(5),
                TotpRequired: true));
            await RecordAuditAsync("staff.login.totp_required", "ورود رمز عبور موفق بود؛ کد TOTP درخواست شد", user.TenantCode, user.Id, user.Email, cancellationToken);
            return RedirectToPage("/Admin/LoginTotp");
        }

        if (HasTrustedDevice(user.Id))
        {
            await SignInUserAsync(user, Input.RememberMe, cancellationToken);
            return LocalRedirectSafe(user.Role);
        }

        var challenge = await deviceOtp.CreateChallengeAsync(user.Id, user.Email, user.TenantCode, cancellationToken);
        if (!challenge.Succeeded || challenge.ChallengeId is null)
        {
            ModelState.AddModelError(string.Empty, challenge.ErrorMessage ?? "ارسال کد تأیید ممکن نشد.");
            return Page();
        }

        StaffPendingLoginCookie.Set(HttpContext, new StaffPendingLogin(challenge.ChallengeId, user.Id, Input.RememberMe, ReturnUrl, challenge.ExpiresAt ?? DateTimeOffset.UtcNow.AddMinutes(2)));
        await RecordAuditAsync("staff.login.otp_required", "ورود رمز عبور موفق بود؛ OTP دستگاه جدید ارسال شد", user.TenantCode, user.Id, user.Email, cancellationToken);
        return RedirectToPage("/Admin/LoginOtp");
    }

    internal async Task SignInUserAsync(
        StaffUser user,
        bool rememberMe,
        CancellationToken cancellationToken,
        bool mfaEnrollmentRequired = false)
    {
        await HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            StaffClaims.Create(user, mfaEnrollmentRequired: mfaEnrollmentRequired),
            new AuthenticationProperties { IsPersistent = rememberMe, ExpiresUtc = DateTimeOffset.UtcNow.AddHours(rememberMe ? 24 : 8) });
        await staff.UpdateLastLoginAsync(user.Id, DateTimeOffset.UtcNow, cancellationToken);
        if (mfaEnrollmentRequired)
        {
            await RecordAuditAsync("staff.login.mfa_enrollment_required", "ورود موفق بود؛ فعال‌سازی اجباری TOTP آغاز شد", user.TenantCode, user.Id, user.Email, cancellationToken);
            return;
        }

        var refresh = await refreshTokens.IssueAsync(user, cancellationToken);
        StaffRefreshCookies.Append(HttpContext, refresh);
        await RecordAuditAsync("staff.login.succeeded", "ورود موفق به پنل مدیریت", user.TenantCode, user.Id, user.Email, cancellationToken);
    }

    internal bool HasTrustedDevice(Guid userId)
    {
        if (!Request.Cookies.TryGetValue(DeviceCookieName, out var raw) || string.IsNullOrWhiteSpace(raw)) return false;
        try
        {
            var json = dataProtection.CreateProtector(DevicePurpose).Unprotect(raw);
            var payload = JsonSerializer.Deserialize<DeviceCookie>(json);
            return payload is not null && payload.UserId == userId && payload.ExpiresAt > DateTimeOffset.UtcNow;
        }
        catch { return false; }
    }

    internal void SetTrustedDevice(Guid userId, bool rememberMe)
    {
        var payload = new DeviceCookie(userId, DateTimeOffset.UtcNow.AddDays(rememberMe ? 30 : 1));
        var json = JsonSerializer.Serialize(payload);
        var protectedValue = dataProtection.CreateProtector(DevicePurpose).Protect(json);
        Response.Cookies.Append(DeviceCookieName, protectedValue, new CookieOptions
        {
            HttpOnly = true,
            Secure = Request.IsHttps,
            SameSite = SameSiteMode.Lax,
            IsEssential = true,
            Expires = payload.ExpiresAt,
        });
    }

    internal IActionResult LocalRedirectSafe(string? role = null) => Url.IsLocalUrl(ReturnUrl) ? LocalRedirect(ReturnUrl!) : Redirect(StaffRedirects.ForRole(role));

    private async Task RecordAuditAsync(string action, string summary, string? tenantCode, Guid? actorId, string? actorEmail, CancellationToken cancellationToken)
    {
        try
        {
            await audit.RecordAsync(new AuditEntry(action, summary, TenantCode: tenantCode, ActorId: actorId, ActorEmail: actorEmail, EntityType: "staff_user", EntityId: actorId?.ToString(), IpAddress: HttpContext.Connection.RemoteIpAddress?.ToString()), cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogAuditFailure(logger, action, ex);
        }
    }

    [LoggerMessage(EventId = 1001, Level = LogLevel.Error, Message = "Could not record staff login audit event {Action}.")]
    private static partial void LogAuditFailure(ILogger logger, string action, Exception exception);

    public sealed class LoginInput
    {
        [Required(ErrorMessage = "ایمیل را وارد کنید.")]
        [EmailAddress(ErrorMessage = "ایمیل معتبر نیست.")]
        [StringLength(254, ErrorMessage = "ایمیل بیش از حد طولانی است.")]
        public string Email { get; set; } = string.Empty;

        [Required(ErrorMessage = "رمز عبور را وارد کنید.")]
        [StringLength(200, MinimumLength = 10, ErrorMessage = "رمز عبور باید حداقل ۱۰ نویسه باشد.")]
        public string Password { get; set; } = string.Empty;

        public bool RememberMe { get; set; }
    }

    internal sealed record DeviceCookie(Guid UserId, DateTimeOffset ExpiresAt);
}

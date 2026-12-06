using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using InsuHub.Application.Auditing;
using InsuHub.Application.Identity;
using InsuHub.Domain.Identity;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Authentication;
using Net.Codecrete.QrCodeGenerator;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;

namespace InsuHub.SuperAdmin.Pages.Admin;

/// <summary>FR-AUTH-006: TOTP enrollment, recovery codes, and disable flow for platform roles.</summary>
[Authorize(Policy = StaffPolicies.PlatformSupportRead)]
public sealed class SecurityModel(
    IStaffDirectory staff,
    IStaffTotpService totp,
    IStaffRefreshTokenService refreshTokens,
    IAuditLog audit,
    IOptions<StaffMfaOptions> mfaOptions) : PageModel
{
    [BindProperty]
    public string PendingSecret { get; set; } = string.Empty;

    [BindProperty]
    public string PendingRecoveryCodes { get; set; } = string.Empty;

    [BindProperty]
    public SetupInput Setup { get; set; } = new();

    [BindProperty]
    public DisableInput Disable { get; set; } = new();

    public bool IsEnabled { get; private set; }

    public bool IsEnforced { get; private set; }

    public bool EnrollmentRequired => IsEnforced && !IsEnabled;

    public int RemainingRecoveryCodes { get; private set; }

    public string OtpAuthUri { get; private set; } = string.Empty;
    public string QrCodeSvg { get; private set; } = string.Empty;

    public string[] NewRecoveryCodes { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        ViewData["Title"] = "امنیت حساب | InsuHub";
        ViewData["Heading"] = "امنیت حساب";
        await LoadStateAsync(cancellationToken);
        return Page();
    }

    public async Task<IActionResult> OnPostBeginAsync(CancellationToken cancellationToken)
    {
        ViewData["Title"] = "امنیت حساب | InsuHub";
        ViewData["Heading"] = "امنیت حساب";
        var user = await CurrentUserAsync(cancellationToken);
        if (user is null) return RedirectToPage("/Admin/Login");

        if (user.IsTotpEnabled)
        {
            ModelState.AddModelError(string.Empty, "ورود دو مرحله‌ای از قبل فعال است.");
            await LoadStateAsync(cancellationToken);
            return Page();
        }

        PendingSecret = totp.GenerateSecret();
        PendingRecoveryCodes = string.Join('\n', totp.GenerateRecoveryCodes());
        OtpAuthUri = totp.BuildOtpAuthUri(user, PendingSecret);
        await LoadStateAsync(cancellationToken);
        return Page();
    }

    public async Task<IActionResult> OnPostEnableAsync(CancellationToken cancellationToken)
    {
        ViewData["Title"] = "امنیت حساب | InsuHub";
        ViewData["Heading"] = "امنیت حساب";
        var user = await CurrentUserAsync(cancellationToken);
        if (user is null) return RedirectToPage("/Admin/Login");

        if (user.IsTotpEnabled)
        {
            ModelState.AddModelError(string.Empty, "ورود دو مرحله‌ای از قبل فعال است.");
            await LoadStateAsync(cancellationToken);
            return Page();
        }

        if (string.IsNullOrWhiteSpace(PendingSecret) || string.IsNullOrWhiteSpace(PendingRecoveryCodes))
        {
            ModelState.AddModelError(string.Empty, "راه‌اندازی منقضی شده است. دوباره شروع کنید.");
            await LoadStateAsync(cancellationToken);
            return Page();
        }

        OtpAuthUri = totp.BuildOtpAuthUri(user, PendingSecret);
        // Validate only the enrollment form; the disable input belongs to another handler.
        ModelState.Clear();
        TryValidateModel(Setup, nameof(Setup));
        if (!ModelState.IsValid)
        {
            await LoadStateAsync(cancellationToken);
            return Page();
        }

        if (!totp.VerifyCode(PendingSecret, Setup.Code, DateTimeOffset.UtcNow))
        {
            ModelState.AddModelError(string.Empty, "کد ۶ رقمی برنامه احراز هویت نادرست است.");
            await LoadStateAsync(cancellationToken);
            return Page();
        }

        var codes = PendingRecoveryCodes
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var hashes = codes.Select(code => totp.HashRecoveryCode(user.Id, code)).ToArray();
        user.EnableTotp(PendingSecret, hashes, DateTimeOffset.UtcNow);
        if (!await staff.UpdateAsync(user, cancellationToken))
        {
            ModelState.AddModelError(string.Empty, "ذخیره تنظیمات امنیتی ممکن نشد.");
            await LoadStateAsync(cancellationToken);
            return Page();
        }

        await HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            StaffClaims.Create(user, mfaVerified: true),
            new AuthenticationProperties { ExpiresUtc = DateTimeOffset.UtcNow.AddHours(8) });
        StaffRefreshCookies.Append(HttpContext, await refreshTokens.IssueAsync(user, cancellationToken));

        TempData["RecoveryCodes"] = string.Join('\n', codes);
        await audit.RecordAsync(new AuditEntry(
            "staff.totp.enabled",
            "ورود دو مرحله‌ای TOTP برای حساب پلتفرم فعال شد",
            TenantCode: user.TenantCode,
            ActorId: user.Id,
            ActorEmail: user.Email,
            EntityType: "staff_user",
            EntityId: user.Id.ToString(),
            IpAddress: HttpContext.Connection.RemoteIpAddress?.ToString()), cancellationToken);

        return RedirectToPage("/Admin/Security");
    }

    public async Task<IActionResult> OnPostDisableAsync(CancellationToken cancellationToken)
    {
        ViewData["Title"] = "امنیت حساب | InsuHub";
        ViewData["Heading"] = "امنیت حساب";
        var user = await CurrentUserAsync(cancellationToken);
        if (user is null) return RedirectToPage("/Admin/Login");

        if (mfaOptions.Value.RequirePlatformAdminTotp && user.Role == StaffRoles.PlatformAdmin)
        {
            ModelState.AddModelError(string.Empty, "ورود دو مرحله‌ای برای حساب مدیر پلتفرم الزامی است و قابل غیرفعال‌سازی نیست.");
            await LoadStateAsync(cancellationToken);
            return Page();
        }

        if (!user.IsTotpEnabled)
        {
            ModelState.AddModelError(string.Empty, "ورود دو مرحله‌ای فعال نیست.");
            await LoadStateAsync(cancellationToken);
            return Page();
        }

        // Validate only the disable form; the enrollment input belongs to another handler.
        ModelState.Clear();
        TryValidateModel(Disable, nameof(Disable));
        if (!ModelState.IsValid)
        {
            await LoadStateAsync(cancellationToken);
            return Page();
        }

        var code = Disable.Code.Trim();
        var valid = totp.VerifyCode(user.TotpSecret, code, DateTimeOffset.UtcNow);
        if (!valid && user.ConsumeRecoveryCode(totp.HashRecoveryCode(user.Id, code)))
        {
            valid = await staff.UpdateAsync(user, cancellationToken);
        }

        if (!valid)
        {
            ModelState.AddModelError(string.Empty, "کد تأیید یا کد بازیابی نادرست است.");
            await LoadStateAsync(cancellationToken);
            return Page();
        }

        user.DisableTotp();
        await staff.UpdateAsync(user, cancellationToken);
        await audit.RecordAsync(new AuditEntry(
            "staff.totp.disabled",
            "ورود دو مرحله‌ای TOTP غیرفعال شد",
            TenantCode: user.TenantCode,
            ActorId: user.Id,
            ActorEmail: user.Email,
            EntityType: "staff_user",
            EntityId: user.Id.ToString(),
            IpAddress: HttpContext.Connection.RemoteIpAddress?.ToString()), cancellationToken);

        TempData["SecurityMessage"] = "ورود دو مرحله‌ای غیرفعال شد.";
        return RedirectToPage("/Admin/Security");
    }

    private async Task LoadStateAsync(CancellationToken cancellationToken)
    {
        var user = await CurrentUserAsync(cancellationToken);
        IsEnabled = user?.IsTotpEnabled == true;
        IsEnforced = mfaOptions.Value.RequirePlatformAdminTotp
            && user?.Role == StaffRoles.PlatformAdmin;
        RemainingRecoveryCodes = user?.TotpRecoveryCodeHashes
            .Split('\n', StringSplitOptions.RemoveEmptyEntries).Length ?? 0;
        if (!string.IsNullOrWhiteSpace(PendingSecret) && user is not null)
        {
            OtpAuthUri = totp.BuildOtpAuthUri(user, PendingSecret);
            QrCodeSvg = BuildQrCode(OtpAuthUri);
        }

        NewRecoveryCodes = ReadTempRecoveryCodes();
    }

    private async Task<StaffUser?> CurrentUserAsync(CancellationToken cancellationToken)
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(raw, out var id)
            ? await staff.FindByIdAsync(id, cancellationToken)
            : null;
    }

    private string[] ReadTempRecoveryCodes()
    {
        var raw = TempData["RecoveryCodes"] as string;
        return string.IsNullOrWhiteSpace(raw)
            ? []
            : raw.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    private static string BuildQrCode(string text)
    {
        // Render as an inline SVG so the secret never leaves the page via a third-party service.
        var qr = QrCode.EncodeText(text, QrCode.Ecc.Medium);
        var svg = qr.ToSvgString(4);
        // ToSvgString emits a viewBox but no width/height, which can collapse to 0x0 when
        // embedded inline. Pin an explicit display size while keeping the viewBox for scaling.
        return svg.Replace("<svg ", "<svg width=\"220\" height=\"220\" focusable=\"false\" aria-label=\"QR code\" ", StringComparison.Ordinal);
    }

    public sealed class SetupInput
    {
        [Required(ErrorMessage = "کد ۶ رقمی را وارد کنید.")]
        [RegularExpression("^[0-9]{6}$", ErrorMessage = "کد باید ۶ رقم باشد.")]
        public string Code { get; set; } = string.Empty;
    }

    public sealed class DisableInput
    {
        [Required(ErrorMessage = "برای غیرفعال‌سازی، کد تأیید یا کد بازیابی را وارد کنید.")]
        [StringLength(20, MinimumLength = 6)]
        public string Code { get; set; } = string.Empty;
    }
}

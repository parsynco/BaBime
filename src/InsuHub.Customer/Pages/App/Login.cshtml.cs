using InsuHub.Web.Hosting;
using InsuHub.Application.Identity;
using InsuHub.Application.Platform;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;

namespace InsuHub.Customer.Pages.App;

[IgnoreAntiforgeryToken]
public sealed class LoginModel(
    ICustomerOtpService otp,
    IOptions<PlatformOptions> platform) : PageModel
{
    public string TenantCode { get; private set; } = string.Empty;
    [BindProperty(SupportsGet = true)] public string? Phone { get; set; }
    public string? Error { get; set; }

    private string ResolveTenant() => TenantHost.GetTenantCode(Request.Host.Host, platform.Value.BaseDomain) ?? platform.Value.DefaultTenantCode;

    public void OnGet(string? tenantCode)
    {
        ViewData["Title"] = "ورود مشتری | InsuHub";
        TenantCode = tenantCode ?? ResolveTenant();
    }

    public async Task<IActionResult> OnPostAsync(string? tenantCode, string? phone, CancellationToken ct)
    {
        TenantCode = tenantCode ?? ResolveTenant();
        var p = (phone ?? Phone ?? "").Trim();
        if (p.Length < 10)
        {
            Error = "شماره موبایل را به صورت کامل وارد کنید.";
            Phone = p;
            return Page();
        }
        var result = await otp.RequestAsync(new OtpRequestCommand(TenantCode, p), ct);
        if (!result.Succeeded)
        {
            Error = result.ErrorMessage ?? "ارسال کد تأیید ممکن نشد.";
            Phone = p;
            return Page();
        }
        return RedirectToPage("LoginCode", new { tenantCode = TenantCode, phone = p });
    }
}
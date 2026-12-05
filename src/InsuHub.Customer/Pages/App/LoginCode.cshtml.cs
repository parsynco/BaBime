using InsuHub.Web.Hosting;
using InsuHub.Application.Identity;
using InsuHub.Application.Platform;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;

namespace InsuHub.Customer.Pages.App;

[IgnoreAntiforgeryToken]
public sealed class LoginCodeModel(
    ICustomerOtpService otp,
    IOptions<PlatformOptions> platform) : PageModel
{
    public string TenantCode { get; private set; } = string.Empty;
    public string Phone { get; private set; } = string.Empty;
    [BindProperty] public string? Code { get; set; }
    public string? Error { get; set; }

    private string ResolveTenant() => TenantHost.GetTenantCode(Request.Host.Host, platform.Value.BaseDomain) ?? platform.Value.DefaultTenantCode;

    public void OnGet(string? tenantCode, string? phone)
    {
        ViewData["Title"] = "تأیید کد | InsuHub";
        TenantCode = tenantCode ?? ResolveTenant();
        Phone = phone ?? "";
    }

    public async Task<IActionResult> OnPostAsync(string? tenantCode, string? phone, string? code, CancellationToken ct)
    {
        TenantCode = tenantCode ?? ResolveTenant();
        Phone = phone ?? "";
        var c = (code ?? Code ?? "").Trim();
        if (c.Length < 4)
        {
            Error = "کد تأیید را به صورت کامل وارد کنید.";
            Code = c;
            return Page();
        }
        var result = await otp.VerifyAsync(new OtpVerifyCommand(TenantCode, Phone, c), ct);
        if (!result.Succeeded || result.Auth is null)
        {
            Error = result.ErrorMessage ?? "کد تأیید نامعتبر است.";
            Code = c;
            return Page();
        }
        // Store the JWT access token in an HttpOnly cookie so Razor/API calls can authenticate.
        Response.Cookies.Append("insuhub.customer.access", result.Auth.AccessToken, new CookieOptions
        {
            HttpOnly = true,
            Secure = Request.IsHttps,
            SameSite = SameSiteMode.Lax,
            Expires = result.Auth.AccessTokenExpiresAt,
            Path = "/",
        });
        if (!string.IsNullOrWhiteSpace(result.RefreshToken) && result.RefreshTokenExpiresAt.HasValue)
        {
            Response.Cookies.Append("insuhub.customer.refresh", result.RefreshToken, new CookieOptions
            {
                HttpOnly = true,
                Secure = Request.IsHttps,
                SameSite = SameSiteMode.Lax,
                Expires = result.RefreshTokenExpiresAt.Value,
                Path = "/api/v1/auth",
            });
        }
        return Redirect("/app");
    }
}
using InsuHub.Application.Platform;
using InsuHub.Application.Tenancy;
using InsuHub.Web.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;

namespace InsuHub.Customer.Pages.Public;

public sealed class StartModel(
    ITenantDirectory tenants,
    IOptions<PlatformOptions> platform) : PageModel
{
    public string? ErrorTitle { get; private set; }

    public string? ErrorMessage { get; private set; }

    public string? SupportPhone { get; private set; }

    public string? DefaultTenantCode { get; private set; }

    public async Task<IActionResult> OnGetAsync(string? broker, CancellationToken cancellationToken)
    {
        var options = platform.Value;
        var defaultTenant = await tenants.FindByCodeAsync(options.DefaultTenantCode, cancellationToken);
        DefaultTenantCode = defaultTenant?.IsActive == true ? defaultTenant.Code : null;

        if (string.IsNullOrWhiteSpace(broker))
        {
            return defaultTenant?.IsActive == true
                ? Redirect(TenantHost.BuildTenantUrl(Request, defaultTenant.Code, options.BaseDomain))
                : Unavailable("کارگزاری پیش‌فرض در دسترس نیست.");
        }

        var tenant = await tenants.FindByCodeAsync(broker, cancellationToken);

        if (tenant is null)
        {
            // FR-LAND-003: tenant.
            return defaultTenant?.IsActive == true
                ? Redirect(TenantHost.BuildTenantUrl(
                    Request,
                    defaultTenant.Code,
                    options.BaseDomain,
                    notice: "broker_not_found"))
                : Unavailable("کارگزاری موردنظر پیدا نشد.");
        }

        if (!tenant.IsActive)
        {
            // FR-LAND-002: tenant.
            Response.StatusCode = StatusCodes.Status403Forbidden;
            ErrorTitle = "این کارگزاری موقتاً غیرفعال است";
            ErrorMessage = "ورود به پنل این کارگزاری در حال حاضر ممکن نیست. اگر لینک را از کارگزاری دریافت کرده‌اید، بعداً دوباره تلاش کنید یا با پشتیبانی تماس بگیرید.";
            SupportPhone = tenant.Branding.SupportPhone;
            return Page();
        }

        return Redirect(TenantHost.BuildTenantUrl(Request, tenant.Code, options.BaseDomain));
    }

    private PageResult Unavailable(string message)
    {
        Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        ErrorTitle = "سرویس موقتاً در دسترس نیست";
        ErrorMessage = message;
        return Page();
    }
}

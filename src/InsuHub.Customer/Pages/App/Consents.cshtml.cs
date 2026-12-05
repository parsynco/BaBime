using InsuHub.Web.Hosting;
using System.Security.Claims;
using InsuHub.Application.Consent;
using InsuHub.Application.Platform;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;

namespace InsuHub.Customer.Pages.App;

public sealed class ConsentsModel(
    ICustomerConsentService consents,
    IOptions<PlatformOptions> platform) : PageModel
{
    public bool IsAuthenticated => User.Identity?.IsAuthenticated == true;
    public string TenantCode { get; private set; } = string.Empty;
    public IReadOnlyList<CustomerConsent> Items { get; private set; } = Array.Empty<CustomerConsent>();
    public string? Error { get; set; }
    public string? Message { get; set; }

    [BindProperty] public string? Kind { get; set; } = ConsentKinds.Terms;
    [BindProperty] public string? Version { get; set; } = "1.0";

    private string ResolveTenant() => TenantHost.GetTenantCode(Request.Host.Host, platform.Value.BaseDomain) ?? platform.Value.DefaultTenantCode;

    private bool TryCaller(out string tenantCode, out Guid customerId)
    {
        tenantCode = User.FindFirstValue("tenant_code") ?? string.Empty;
        var idValue = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        customerId = Guid.Empty;
        if (string.IsNullOrWhiteSpace(tenantCode)) tenantCode = ResolveTenant();
        return Guid.TryParse(idValue, out customerId);
    }

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        ViewData["Title"] = "رضایت‌نامه‌ها | InsuHub";
        TenantCode = ResolveTenant();
        if (!IsAuthenticated || !TryCaller(out var tc, out var customerId))
        {
            return Redirect("/app/login");
        }
        TenantCode = tc;
        Items = await consents.ListAsync(TenantCode, customerId, ct);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        TenantCode = ResolveTenant();
        if (!IsAuthenticated || !TryCaller(out var tc, out var customerId))
        {
            return Redirect("/app/login");
        }
        TenantCode = tc;
        var kind = (Kind ?? string.Empty).Trim().ToLowerInvariant();
        var version = (Version ?? string.Empty).Trim();
        if (!ConsentKinds.IsKnown(kind) || version.Length is < 1 or > 32)
        {
            Error = "نوع یا نسخه رضایت‌نامه معتبر نیست.";
            Items = await consents.ListAsync(TenantCode, customerId, ct);
            return Page();
        }
        await consents.RecordAsync(TenantCode, customerId, kind, version, HttpContext.Connection.RemoteIpAddress?.ToString(), Request.Headers.UserAgent.ToString(), ct);
        Message = "رضایت ثبت شد.";
        Items = await consents.ListAsync(TenantCode, customerId, ct);
        return Page();
    }
}
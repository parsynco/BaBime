using InsuHub.Web.Hosting;
using System.Security.Claims;
using InsuHub.Application.Consent;
using InsuHub.Application.Platform;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;

namespace InsuHub.Customer.Pages.App;

public sealed class DataRequestsModel(
    IDataSubjectRequestService dataRequests,
    IOptions<PlatformOptions> platform) : PageModel
{
    public bool IsAuthenticated => User.Identity?.IsAuthenticated == true;
    public string TenantCode { get; private set; } = string.Empty;
    public IReadOnlyList<DataSubjectRequest> Items { get; private set; } = Array.Empty<DataSubjectRequest>();
    public string? Error { get; set; }
    public string? Message { get; set; }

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
        ViewData["Title"] = "درخواست داده | InsuHub";
        TenantCode = ResolveTenant();
        if (!IsAuthenticated || !TryCaller(out var tc, out var customerId))
        {
            return Redirect("/app/login");
        }
        TenantCode = tc;
        Items = await dataRequests.ListForCustomerAsync(TenantCode, customerId, ct);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(string? kind, CancellationToken ct)
    {
        TenantCode = ResolveTenant();
        if (!IsAuthenticated || !TryCaller(out var tc, out var customerId))
        {
            return Redirect("/app/login");
        }
        TenantCode = tc;
        if (kind == "access")
        {
            await dataRequests.RequestAccessAsync(TenantCode, customerId, null, ct);
            Message = "درخواست دسترسی ثبت شد.";
        }
        else if (kind == "deletion")
        {
            await dataRequests.RequestDeletionAsync(TenantCode, customerId, null, ct);
            Message = "درخواست حذف ثبت شد.";
        }
        else
        {
            Error = "نوع درخواست نامعتبر است.";
        }
        Items = await dataRequests.ListForCustomerAsync(TenantCode, customerId, ct);
        return Page();
    }
}
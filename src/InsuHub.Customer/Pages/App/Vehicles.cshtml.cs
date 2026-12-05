using InsuHub.Web.Hosting;
using System.Security.Claims;
using InsuHub.Application.Customers;
using InsuHub.Application.Platform;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;

namespace InsuHub.Customer.Pages.App;

public sealed class VehiclesModel(
    ISavedVehicleStore store,
    TimeProvider time,
    IOptions<PlatformOptions> platform) : PageModel
{
    public bool IsAuthenticated => User.Identity?.IsAuthenticated == true;
    public string TenantCode { get; private set; } = string.Empty;
    public IReadOnlyList<SavedVehicle> Items { get; private set; } = Array.Empty<SavedVehicle>();
    public string? Error { get; set; }
    public string? Message { get; set; }

    [BindProperty] public string? Plate { get; set; }
    [BindProperty] public string? Nickname { get; set; }
    [BindProperty] public string? OwnerNationalId { get; set; }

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
        ViewData["Title"] = "خودروهای من | InsuHub";
        TenantCode = ResolveTenant();
        if (!IsAuthenticated || !TryCaller(out var tc, out var customerId))
        {
            return Redirect("/app/login");
        }
        TenantCode = tc;
        Items = await store.ListForCustomerAsync(TenantCode, customerId, ct);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        ViewData["Title"] = "خودروهای من | InsuHub";
        TenantCode = ResolveTenant();
        if (!IsAuthenticated || !TryCaller(out var tc, out var customerId))
        {
            return Redirect("/app/login");
        }
        TenantCode = tc;
        if (string.IsNullOrWhiteSpace(Plate))
        {
            Error = "پلاک خودرو الزامی است.";
            Items = await store.ListForCustomerAsync(TenantCode, customerId, ct);
            return Page();
        }
        var vehicle = new SavedVehicle(Guid.NewGuid(), TenantCode, customerId, Plate.Trim(), Nickname?.Trim(), OwnerNationalId?.Trim(), null, null, time.GetUtcNow(), time.GetUtcNow());
        await store.UpsertAsync(vehicle, ct);
        Message = "خودرو ذخیره شد.";
        Items = await store.ListForCustomerAsync(TenantCode, customerId, ct);
        Plate = Nickname = OwnerNationalId = null;
        return Page();
    }

    public async Task<IActionResult> OnPostDeleteAsync(Guid id, CancellationToken ct)
    {
        TenantCode = ResolveTenant();
        if (!IsAuthenticated || !TryCaller(out var tc, out var customerId))
        {
            return Redirect("/app/login");
        }
        TenantCode = tc;
        await store.DeleteAsync(TenantCode, customerId, id, ct);
        return RedirectToPage("Vehicles");
    }
}
using InsuHub.Web.Hosting;
using System.Security.Claims;
using InsuHub.Application.Orders;
using InsuHub.Application.Policies;
using InsuHub.Application.Platform;
using InsuHub.Domain.Orders;
using InsuHub.Domain.Policies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;

namespace InsuHub.Customer.Pages.App;

public sealed class OrderModel(
    IOrderService orders,
    IPaymentStore payments,
    IPolicyStore policies,
    IOptions<PlatformOptions> platform) : PageModel
{
    public bool IsAuthenticated => User.Identity?.IsAuthenticated == true;
    public string TenantCode { get; private set; } = string.Empty;
    public Order? Order { get; private set; }
    public IReadOnlyList<Payment> Payments { get; private set; } = Array.Empty<Payment>();
    public Policy? Policy { get; private set; }
    public string? Error { get; set; }

    private string ResolveTenant() => TenantHost.GetTenantCode(Request.Host.Host, platform.Value.BaseDomain) ?? platform.Value.DefaultTenantCode;

    private bool TryCaller(out string tenantCode, out Guid customerId)
    {
        tenantCode = User.FindFirstValue("tenant_code") ?? string.Empty;
        var idValue = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        customerId = Guid.Empty;
        if (string.IsNullOrWhiteSpace(tenantCode)) tenantCode = ResolveTenant();
        return Guid.TryParse(idValue, out customerId);
    }

    public async Task<IActionResult> OnGetAsync(string id, CancellationToken ct)
    {
        ViewData["Title"] = "جزئیات سفارش | InsuHub";
        TenantCode = ResolveTenant();
        if (!IsAuthenticated || !TryCaller(out var tc, out var customerId))
        {
            return Redirect("/app/login");
        }
        TenantCode = tc;
        Order = await orders.GetAsync(TenantCode, customerId, id, ct);
        if (Order is null)
        {
            Error = "سفارش یافت نشد.";
            return Page();
        }
        Payments = await payments.ListForOrderAsync(TenantCode, id, ct);
        Policy = await policies.FindByOrderAsync(TenantCode, id, ct);
        return Page();
    }
}
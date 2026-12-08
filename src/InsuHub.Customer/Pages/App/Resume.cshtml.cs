using InsuHub.Web.Hosting;
using System.Security.Claims;
using InsuHub.Application.Orders;
using InsuHub.Application.Platform;
using InsuHub.Domain.Orders;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;

namespace InsuHub.Customer.Pages.App;

[IgnoreAntiforgeryToken]
public sealed class ResumeModel(
    IOrderService orders,
    IPaymentService payments,
    IOptions<PlatformOptions> platform) : PageModel
{
    public bool IsAuthenticated => User.Identity?.IsAuthenticated == true;
    public string TenantCode { get; private set; } = string.Empty;
    public string OrderNo { get; set; } = string.Empty;
    public Order? Order { get; set; }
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

    public void OnGet()
    {
        ViewData["Title"] = "ادامه پرونده | InsuHub";
        TenantCode = ResolveTenant();
    }

    public async Task<IActionResult> OnPostAsync(string? orderNo, CancellationToken ct)
    {
        TenantCode = ResolveTenant();
        if (!IsAuthenticated || !TryCaller(out var tc, out var customerId))
        {
            return Redirect("/app/login");
        }
        TenantCode = tc;
        OrderNo = (orderNo ?? "").Trim();
        if (!long.TryParse(OrderNo, out var ono))
        {
            Error = "شماره سفارش نامعتبر است.";
            return Page();
        }
        var list = await orders.ListAsync(TenantCode, customerId, ct);
        Order = list.FirstOrDefault(o => o.OrderNo == ono);
        if (Order is null)
        {
            Error = "پرونده‌ای با این شماره برای شما ثبت نشده است.";
            return Page();
        }
        Message = $"پرونده #{Order.OrderNo} بازیابی شد.";
        return Page();
    }

    public async Task<IActionResult> OnPostPayAsync(string? orderId, CancellationToken ct)
    {
        TenantCode = ResolveTenant();
        if (!IsAuthenticated || !TryCaller(out var tc, out var customerId))
        {
            return Redirect("/app/login");
        }
        TenantCode = tc;
        if (string.IsNullOrWhiteSpace(orderId))
        {
            Error = "سفارش نامعتبر است.";
            return Page();
        }
        var idempotency = Guid.NewGuid().ToString();
        var result = await payments.InitiateAsync(TenantCode, customerId, orderId, idempotency, cancellationToken: ct);
        if (!result.Succeeded || result.Payment is null)
        {
            Error = result.ErrorMessage ?? "اتصال به درگاه پرداخت ممکن نشد.";
            return Page();
        }
        if (!string.IsNullOrWhiteSpace(result.RedirectUrl) && result.Payment.Gateway != "mock")
        {
            return Redirect(result.RedirectUrl!);
        }
        Message = "درگاه آزمایشی آماده است.";
        Order = await orders.GetAsync(TenantCode, customerId, orderId, ct);
        return Page();
    }
}
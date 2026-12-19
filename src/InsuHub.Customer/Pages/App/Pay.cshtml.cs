using System.Security.Claims;
using InsuHub.Application.Identity;
using InsuHub.Application.Orders;
using InsuHub.Application.Platform;
using InsuHub.Domain.Orders;
using InsuHub.Web.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;

namespace InsuHub.Customer.Pages.App;

public sealed class PayModel(
    IPaymentLinkService paymentLinks,
    IOrderStore orderStore,
    IPaymentService payments,
    IOptions<PlatformOptions> platform) : PageModel
{
    public string TenantCode { get; private set; } = string.Empty;
    public PaymentLink? Link { get; private set; }
    public Order? Order { get; private set; }
    public string? Error { get; set; }
    public string? RedirectUrl { get; set; }

    private string ResolveTenant() => TenantHost.GetTenantCode(Request.Host.Host, platform.Value.BaseDomain) ?? platform.Value.DefaultTenantCode;

    [BindProperty(SupportsGet = true)] public string? Token { get; set; }

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        TenantCode = ResolveTenant();
        if (string.IsNullOrWhiteSpace(Token)) { Error = "توکن یافت نشد."; return Page(); }
        Link = await paymentLinks.GetByTokenHashAsync(TenantCode, Token, ct);
        if (Link is null) { Error = "لینک یافت نشد."; return Page(); }
        if (Link.Status != "active" || Link.ExpiresAt < DateTimeOffset.UtcNow)
        {
            Error = "لینک منقضی یا استفاده شده است.";
            return Page();
        }
        Order = await orderStore.FindAsync(TenantCode, Link.OrderId, ct);
        if (Order is null) { Error = "سفارش یافت نشد."; return Page(); }
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        TenantCode = ResolveTenant();
        if (string.IsNullOrWhiteSpace(Token)) { Error = "توکن یافت نشد."; return Page(); }
        Link = await paymentLinks.GetByTokenHashAsync(TenantCode, Token, ct);
        if (Link is null || Link.Status != "active" || Link.ExpiresAt < DateTimeOffset.UtcNow)
        {
            Error = "لینک منقضی یا استفاده شده است.";
            return Page();
        }
        Order = await orderStore.FindAsync(TenantCode, Link.OrderId, ct);
        if (Order is null) { Error = "سفارش یافت نشد."; return Page(); }

        // Require authenticated customer
        if (!User.Identity?.IsAuthenticated == true)
        {
            return Redirect($"/app/login?returnUrl=/app/pay?token={Uri.EscapeDataString(Token)}");
        }
        var idValue = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        if (!Guid.TryParse(idValue, out var customerId))
        {
            Error = "کاربر یافت نشد.";
            return Page();
        }
        // verify ownership
        if (Order.CustomerId != customerId)
        {
            Error = "این سفارش به شما تعلق ندارد.";
            return Page();
        }

        var result = await payments.InitiateAsync(TenantCode, customerId, Link.OrderId, Guid.NewGuid().ToString("N"), null, ct);
        if (!result.Succeeded)
        {
            Error = result.ErrorMessage ?? "پرداخت آغاز نشد.";
            return Page();
        }
        await paymentLinks.MarkPaidAsync(TenantCode, Link.Id, ct);
        RedirectUrl = result.RedirectUrl;
        if (!string.IsNullOrWhiteSpace(RedirectUrl))
        {
            return Redirect(RedirectUrl);
        }
        return Page();
    }
}

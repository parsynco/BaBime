using InsuHub.Application.Common;
using InsuHub.Application.Orders;
using InsuHub.Domain.Identity;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using System.Security.Claims;

namespace InsuHub.TenantPanel.Pages.TenantPanel;

[Authorize(Policy = StaffPolicies.Seller)]
public sealed class SellerCreateOrderModel(IOrderService orders, ITenantContext tenant) : PageModel
{
    public string? Message { get; set; }
    public string? Error { get; set; }
    public string? RedirectUrl { get; set; }
    [BindProperty] public Guid CustomerId { get; set; }
    [BindProperty] public string CompanyCode { get; set; } = string.Empty;
    [BindProperty] public string CompanyName { get; set; } = string.Empty;
    [BindProperty] public long Amount { get; set; }
    [BindProperty] public string Type { get; set; } = "standard";
    [BindProperty] public string PaymentMode { get; set; } = "link";

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (tenant.TenantCode is not { } code) return RedirectToPage();
        var sellerId = Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var g) ? g : Guid.Empty;
        try
        {
            var res = await orders.CreateOnBehalfAsync(new CreateOrderOnBehalfCommand(code, sellerId, CustomerId, CompanyCode, CompanyName, Amount, Type, PaymentMode), ct);
            if (!res.Succeeded) { Error = res.ErrorMessage; return Page(); }
            Message = $"سفارش {res.Order!.OrderNo} ایجاد شد.";
            RedirectUrl = res.RedirectUrl;
        }
        catch (Exception ex) { Error = ex.Message; }
        return Page();
    }
}
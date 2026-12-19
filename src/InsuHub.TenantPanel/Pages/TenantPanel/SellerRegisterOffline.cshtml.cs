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
public sealed class SellerRegisterOfflineModel(IPaymentService payments, ITenantContext tenant) : PageModel
{
    public string? Message { get; set; }
    public string? Error { get; set; }

    [BindProperty] public string OrderId { get; set; } = string.Empty;
    [BindProperty] public string TrackingCode { get; set; } = string.Empty;
    [BindProperty] public string Leg { get; set; } = "customer_to_seller";
    [BindProperty] public string SourceOwnerType { get; set; } = "customer";
    [BindProperty] public string? SourceCardNumber { get; set; }
    [BindProperty] public string? SourceAccountNumber { get; set; }
    [BindProperty] public string? SourceBankName { get; set; }
    [BindProperty] public long Amount { get; set; }
    [BindProperty] public string? SellerName { get; set; }
    [BindProperty] public string? SellerPhone { get; set; }
    [BindProperty] public string? SellerEmail { get; set; }
    [BindProperty] public string? ReceiptFileUrl { get; set; }

    public void OnGet() { }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (tenant.TenantCode is not { } code) return RedirectToPage();
        var sellerId = Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var g) ? g : Guid.Empty;
        try
        {
            var res = await payments.RegisterOfflineAsync(new RegisterOfflinePaymentCommand(
                code, OrderId, sellerId, TrackingCode, Leg, SourceOwnerType,
                SourceCardNumber, SourceAccountNumber, SourceBankName, Amount,
                SellerName, SellerPhone, SellerEmail, ReceiptFileUrl), ct);
            if (!res.Succeeded) { Error = res.ErrorMessage; return Page(); }
            Message = "پرداخت آفلاین ثبت شد.";
        }
        catch (Exception ex) { Error = ex.Message; }
        return Page();
    }
}
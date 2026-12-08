using InsuHub.Application.Sellers;
using InsuHub.Domain.Identity;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace InsuHub.TenantPanel.Pages.TenantPanel;

[Authorize(Policy = StaffPolicies.Seller)]
public sealed class MyCustomersModel(ISellerService sellers) : PageModel
{
    public IReadOnlyList<CustomerUser> Items { get; private set; } = [];

    [BindProperty] public string PhoneNumber { get; set; } = string.Empty;
    [BindProperty] public string? DisplayName { get; set; }
    [BindProperty] public string? Email { get; set; }

    [TempData] public string? StatusMessage { get; set; }
    [TempData] public string? ErrorMessage { get; set; }

    private string TenantCode => User.FindFirstValue(StaffClaims.TenantCode) ?? string.Empty;
    private Guid SellerId => Guid.Parse(User.FindFirstValue(System.Security.Claims.ClaimTypes.NameIdentifier)!);

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        Items = await sellers.ListCustomersAsync(TenantCode, SellerId, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IActionResult> OnPostRegisterAsync(CancellationToken cancellationToken)
    {
        try
        {
            await sellers.RegisterCustomerAsync(
                new RegisterSellerCustomerCommand(TenantCode, SellerId, PhoneNumber, DisplayName, Email),
                cancellationToken).ConfigureAwait(false);
            StatusMessage = "مشتری ثبت شد.";
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
        return RedirectToPage();
    }
}
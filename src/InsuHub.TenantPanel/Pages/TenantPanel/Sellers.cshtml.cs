using InsuHub.Application.Sellers;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace InsuHub.TenantPanel.Pages.TenantPanel;

[Authorize(Policy = StaffPolicies.TenantAdmin)]
public sealed class SellersModel(ISellerService sellers) : PageModel
{
    public IReadOnlyList<SellerView> Items { get; private set; } = [];

    [BindProperty]
    public string Email { get; set; } = string.Empty;

    [BindProperty]
    public string DisplayName { get; set; } = string.Empty;

    [BindProperty]
    public string Password { get; set; } = string.Empty;

    [TempData]
    public string? StatusMessage { get; set; }

    [TempData]
    public string? ErrorMessage { get; set; }

    private string TenantCode => User.FindFirstValue(StaffClaims.TenantCode) ?? string.Empty;

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        Items = await sellers.ListAsync(TenantCode, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IActionResult> OnPostCreateAsync(CancellationToken cancellationToken)
    {
        try
        {
            await sellers.CreateAsync(new CreateSellerCommand(TenantCode, Email, DisplayName, Password, null), cancellationToken).ConfigureAwait(false);
            StatusMessage = "فروشنده جدید ثبت شد.";
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostSuspendAsync(Guid id, CancellationToken cancellationToken)
    {
        try
        {
            await sellers.SuspendAsync(TenantCode, id, cancellationToken).ConfigureAwait(false);
            StatusMessage = "فروشنده تعلیق شد.";
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostActivateAsync(Guid id, CancellationToken cancellationToken)
    {
        try
        {
            await sellers.ActivateAsync(TenantCode, id, cancellationToken).ConfigureAwait(false);
            StatusMessage = "فروشنده فعال شد.";
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
        return RedirectToPage();
    }
}
using InsuHub.Application.Billing;
using InsuHub.Domain.Billing;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace InsuHub.TenantPanel.Pages.TenantPanel;

[Authorize(Policy = StaffPolicies.TenantAdmin)]
public sealed class InstallmentPlansModel(IInstallmentService installments) : PageModel
{
    public IReadOnlyList<InstallmentPlan> Items { get; private set; } = [];

    [BindProperty] public string Name { get; set; } = string.Empty;
    [BindProperty] public int NumberOfInstallments { get; set; } = 3;
    [BindProperty] public int IntervalDays { get; set; } = 30;
    [BindProperty] public int DownPaymentPercent { get; set; } = 20;
    [BindProperty] public int InterestRatePercent { get; set; } = 0;
    [BindProperty] public long MinAmount { get; set; } = 0;
    [BindProperty] public long MaxAmount { get; set; } = 0;

    [TempData] public string? StatusMessage { get; set; }
    [TempData] public string? ErrorMessage { get; set; }

    private string TenantCode => User.FindFirstValue(StaffClaims.TenantCode) ?? string.Empty;

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        Items = await installments.ListPlansAsync(TenantCode, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IActionResult> OnPostCreateAsync(CancellationToken cancellationToken)
    {
        try
        {
            await installments.CreatePlanAsync(TenantCode, new InstallmentPlanCommand(Name, NumberOfInstallments, IntervalDays, DownPaymentPercent, InterestRatePercent, MinAmount, MaxAmount), cancellationToken).ConfigureAwait(false);
            StatusMessage = "پلن اقساطی ثبت شد.";
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostDeactivateAsync(Guid id, CancellationToken cancellationToken)
    {
        try
        {
            await installments.DeactivatePlanAsync(TenantCode, id, cancellationToken).ConfigureAwait(false);
            StatusMessage = "پلن غیرفعال شد.";
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
        return RedirectToPage();
    }
}
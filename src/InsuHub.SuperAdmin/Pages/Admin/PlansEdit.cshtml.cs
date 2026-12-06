using System.Security.Claims;
using InsuHub.Application.Billing;
using InsuHub.Domain.Billing;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace InsuHub.SuperAdmin.Pages.Admin;

[Authorize(Policy = StaffPolicies.PlatformAdmin)]
public sealed class PlansEditModel(IPlanService plans) : PageModel
{
    [BindProperty(SupportsGet = true)]
    public string Code { get; set; } = string.Empty;

    [BindProperty]
    public PlanFormInput Input { get; set; } = new();

    [TempData]
    public string? StatusMessage { get; set; }

    [TempData]
    public string? ErrorMessage { get; set; }

    public SubscriptionPlan? Plan { get; private set; }

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        ViewData["Title"] = "ویرایش پلن | مدیریت InsuHub";
        ViewData["Heading"] = "ویرایش پلن";
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";

        var plansList = await plans.ListPlansAsync(cancellationToken).ConfigureAwait(false);
        Plan = plansList.FirstOrDefault(p => string.Equals(p.Code, Code, StringComparison.Ordinal));
        if (Plan is null)
        {
            return NotFound();
        }

        Input = new PlanFormInput
        {
            Code = Plan.Code,
            Name = Plan.Name,
            MonthlyPrice = Plan.MonthlyPrice,
            AnnualPrice = Plan.AnnualPrice,
            MaxUsers = Plan.MaxUsers,
            MaxCasesPerMonth = Plan.MaxCasesPerMonth,
            OcrQuota = Plan.OcrQuota,
            SmsQuota = Plan.SmsQuota,
            Modules = Plan.Modules,
            QuarterlyDiscountPercent = Plan.QuarterlyDiscountPercent,
            YearlyDiscountPercent = Plan.YearlyDiscountPercent,
        };

        return Page();
    }

    public async Task<IActionResult> OnPostUpdateAsync(CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            await OnGetAsync(cancellationToken).ConfigureAwait(false);
            return Page();
        }

        var result = await plans
            .UpdatePlanAsync(
                ActorEmail(),
                ActorId(),
                Code,
                Input.ToPlanInput(),
                cancellationToken)
            .ConfigureAwait(false);

        if (result.Succeeded)
        {
            StatusMessage = "پلن به‌روزرسانی شد؛ تغییر بدون استقرار اعمال می‌شود.";
            return RedirectToPage("/Admin/Plans");
        }

        ErrorMessage = result.ErrorMessage ?? "عملیات انجام نشد.";
        await OnGetAsync(cancellationToken).ConfigureAwait(false);
        return Page();
    }

    public async Task<IActionResult> OnPostToggleAsync(bool active, CancellationToken cancellationToken)
    {
        var result = await plans
            .SetPlanActiveAsync(ActorEmail(), ActorId(), Code, active, cancellationToken)
            .ConfigureAwait(false);

        StatusMessage = active ? "پلن فعال شد." : "پلن غیرفعال شد و قابل تخصیص جدید نیست.";
        return RedirectToPage("/Admin/Plans");
    }

    private Guid? ActorId() =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    private string ActorEmail() => User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name ?? "admin";
}
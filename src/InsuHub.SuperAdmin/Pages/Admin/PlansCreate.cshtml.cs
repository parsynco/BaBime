using System.Security.Claims;
using InsuHub.Application.Billing;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace InsuHub.SuperAdmin.Pages.Admin;

[Authorize(Policy = StaffPolicies.PlatformAdmin)]
public sealed class PlansCreateModel(IPlanService plans) : PageModel
{
    [BindProperty]
    public PlanFormInput Input { get; set; } = new();

    [TempData]
    public string? StatusMessage { get; set; }

    [TempData]
    public string? ErrorMessage { get; set; }

    public void OnGet()
    {
        ViewData["Title"] = "پلن جدید | مدیریت InsuHub";
        ViewData["Heading"] = "پلن جدید";
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            OnGet();
            return Page();
        }

        var result = await plans
            .CreatePlanAsync(ActorEmail(), ActorId(), Input.Code, Input.ToPlanInput(), cancellationToken)
            .ConfigureAwait(false);

        if (result.Succeeded)
        {
            StatusMessage = "پلن جدید ثبت شد.";
            return RedirectToPage("/Admin/Plans");
        }

        ErrorMessage = result.ErrorMessage ?? "عملیات انجام نشد.";
        OnGet();
        return Page();
    }

    private Guid? ActorId() =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    private string ActorEmail() => User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name ?? "admin";
}
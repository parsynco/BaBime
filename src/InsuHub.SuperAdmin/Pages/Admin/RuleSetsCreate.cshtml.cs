using System.Security.Claims;
using InsuHub.Application.Pricing;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace InsuHub.SuperAdmin.Pages.Admin;

[Authorize(Policy = StaffPolicies.PlatformAdmin)]
public sealed class RuleSetsCreateModel(IPlatformCatalogService catalog) : PageModel
{
    [BindProperty]
    public RuleSetInput Input { get; set; } = new();

    [TempData]
    public string? StatusMessage { get; set; }

    [TempData]
    public string? ErrorMessage { get; set; }

    public void OnGet()
    {
        ViewData["Title"] = "ثبت RuleSet جدید | مدیریت InsuHub";
        ViewData["Heading"] = "ثبت نسخه جدید RuleSet";
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            OnGet();
            return Page();
        }

        var result = await catalog
            .CreateRuleSetVersionAsync(
                Actor(),
                Input.Code,
                Input.RoundingUnit,
                Input.MaxDiscountPercent,
                Input.DefaultLeviesAmount,
                cancellationToken)
            .ConfigureAwait(false);

        if (result.Succeeded)
        {
            StatusMessage = "نسخه جدید RuleSet فعال شد.";
            return RedirectToPage("/Admin/RuleSets");
        }

        ErrorMessage = result.ErrorMessage ?? "ثبت RuleSet انجام نشد.";
        OnGet();
        return Page();
    }

    private CatalogActor Actor() => new(
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : Guid.Empty,
        User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name);
}
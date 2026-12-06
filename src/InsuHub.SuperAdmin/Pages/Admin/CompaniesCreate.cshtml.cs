using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using InsuHub.Application.Pricing;
using InsuHub.Domain.Pricing;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace InsuHub.SuperAdmin.Pages.Admin;

[Authorize(Policy = StaffPolicies.PlatformAdmin)]
public sealed class CompaniesCreateModel(IPlatformCatalogService catalog) : PageModel
{
    [BindProperty]
    public CompanyInput Input { get; set; } = new();

    [TempData]
    public string? StatusMessage { get; set; }

    [TempData]
    public string? ErrorMessage { get; set; }

    public void OnGet()
    {
        ViewData["Title"] = "افزودن شرکت بیمه | مدیریت InsuHub";
        ViewData["Heading"] = "افزودن شرکت بیمه";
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
            .CreateCompanyAsync(
                Actor(),
                Input.Code,
                Input.Name,
                Products(Input.OffersBody),
                Input.LogoUrl,
                Input.IsActive,
                Input.ImageLogoUrl,
                Input.FoundedYear,
                Input.BranchCount,
                Input.UserStars,
                cancellationToken)
            .ConfigureAwait(false);

        if (result.Succeeded)
        {
            StatusMessage = "شرکت بیمه به کاتالوگ اضافه شد.";
            return RedirectToPage("/Admin/Companies");
        }

        ErrorMessage = result.ErrorMessage ?? "عملیات انجام نشد.";
        OnGet();
        return Page();
    }

    private static string Products(bool offersBody) => offersBody ? "third_party,body" : "third_party";

    private CatalogActor Actor() => new(
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : Guid.Empty,
        User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name);
}
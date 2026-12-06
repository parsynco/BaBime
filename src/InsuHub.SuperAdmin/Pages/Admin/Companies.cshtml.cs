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
public sealed class CompaniesModel(IPlatformCatalogService catalog) : PageModel
{
    public IReadOnlyList<InsuranceCompany> Companies { get; private set; } = [];

    [BindProperty]
    public CompanyInput Input { get; set; } = new();

    [TempData]
    public string? StatusMessage { get; set; }

    [TempData]
    public string? ErrorMessage { get; set; }

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        ViewData["Title"] = "شرکت‌های بیمه | مدیریت InsuHub";
        ViewData["Heading"] = "کاتالوگ شرکت‌های بیمه";
        Companies = await catalog.ListCompaniesAsync(cancellationToken).ConfigureAwait(false);
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
    }

    public async Task<IActionResult> OnPostCreateAsync(CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            await OnGetAsync(cancellationToken).ConfigureAwait(false);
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

        SetResult(result, "شرکت بیمه به کاتالوگ اضافه شد.");
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostUpdateAsync(
        string code,
        string name,
        string? logoUrl,
        bool active,
        bool body,
        string? imageLogoUrl,
        int? foundedYear,
        int? branchCount,
        int? userStars,
        CancellationToken cancellationToken)
    {
        var result = await catalog
            .UpdateCompanyAsync(Actor(), code, name, Products(body), logoUrl, active, imageLogoUrl, foundedYear, branchCount, userStars, cancellationToken)
            .ConfigureAwait(false);

        SetResult(result, "اطلاعات شرکت به‌روزرسانی شد.");
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostToggleAsync(
        string code,
        bool active,
        CancellationToken cancellationToken)
    {
        var company = (await catalog.ListCompaniesAsync(cancellationToken).ConfigureAwait(false))
            .FirstOrDefault(candidate => string.Equals(candidate.Code, code, StringComparison.Ordinal));

        if (company is null)
        {
            ErrorMessage = "شرکت بیمه یافت نشد.";
            return RedirectToPage();
        }

        var result = await catalog
            .UpdateCompanyAsync(
                Actor(),
                company.Code,
                company.Name,
                company.Products,
                company.LogoUrl,
                active,
                company.ImageLogoUrl,
                company.FoundedYear,
                company.BranchCount,
                company.UserStars,
                cancellationToken)
            .ConfigureAwait(false);

        SetResult(result, active ? "شرکت فعال شد." : "شرکت غیرفعال شد و از نرخ‌گیری کنار می‌رود.");
        return RedirectToPage();
    }

        public async Task<IActionResult> OnPostDeleteAsync(
        string code,
        CancellationToken cancellationToken)
    {
        var result = await catalog
            .DeleteCompanyAsync(Actor(), code, cancellationToken)
            .ConfigureAwait(false);

        SetResult(result, "شرکت بیمه حذف شد.");
        return RedirectToPage();
    }

    private void SetResult(CatalogResult result, string success)
    {
        if (result.Succeeded)
        {
            StatusMessage = success;
        }
        else
        {
            ErrorMessage = result.ErrorMessage ?? "عملیات انجام نشد.";
        }
    }

    private static string Products(bool offersBody) => offersBody ? "third_party,body" : "third_party";

    private CatalogActor Actor() => new(
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : Guid.Empty,
        User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name);
}

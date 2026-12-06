using System.Security.Claims;
using InsuHub.Application.Pricing;
using InsuHub.Domain.Pricing;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace InsuHub.SuperAdmin.Pages.Admin;

[Authorize(Policy = StaffPolicies.PlatformAdmin)]
public sealed class CompaniesEditModel(IPlatformCatalogService catalog) : PageModel
{
    [BindProperty(SupportsGet = true)]
    public string Code { get; set; } = string.Empty;

    [BindProperty]
    public CompanyInput Input { get; set; } = new();

    [TempData]
    public string? StatusMessage { get; set; }

    [TempData]
    public string? ErrorMessage { get; set; }

    public InsuranceCompany? Company { get; private set; }

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        ViewData["Title"] = "ویرایش شرکت بیمه | مدیریت InsuHub";
        ViewData["Heading"] = "ویرایش شرکت بیمه";
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";

        var companies = await catalog.ListCompaniesAsync(cancellationToken).ConfigureAwait(false);
        Company = companies.FirstOrDefault(candidate =>
            string.Equals(candidate.Code, Code, StringComparison.Ordinal));

        if (Company is null)
        {
            return NotFound();
        }

        Input = new CompanyInput
        {
            Code = Company.Code,
            Name = Company.Name,
            LogoUrl = Company.LogoUrl,
            ImageLogoUrl = Company.ImageLogoUrl,
            FoundedYear = Company.FoundedYear,
            BranchCount = Company.BranchCount,
            UserStars = Company.UserStars,
            IsActive = Company.IsActive,
            OffersBody = Company.Offers("body"),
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

        var result = await catalog
            .UpdateCompanyAsync(
                Actor(),
                Code,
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
            StatusMessage = "اطلاعات شرکت به‌روزرسانی شد.";
            return RedirectToPage("/Admin/Companies");
        }

        ErrorMessage = result.ErrorMessage ?? "عملیات انجام نشد.";
        await OnGetAsync(cancellationToken).ConfigureAwait(false);
        return Page();
    }

    public async Task<IActionResult> OnPostDeleteAsync(CancellationToken cancellationToken)
    {
        var result = await catalog
            .DeleteCompanyAsync(Actor(), Code, cancellationToken)
            .ConfigureAwait(false);

        if (result.Succeeded)
        {
            StatusMessage = "شرکت بیمه حذف شد.";
            return RedirectToPage("/Admin/Companies");
        }

        ErrorMessage = result.ErrorMessage ?? "عملیات انجام نشد.";
        await OnGetAsync(cancellationToken).ConfigureAwait(false);
        return Page();
    }

    public async Task<IActionResult> OnPostToggleAsync(bool active, CancellationToken cancellationToken)
    {
        var companies = await catalog.ListCompaniesAsync(cancellationToken).ConfigureAwait(false);
        var company = companies.FirstOrDefault(candidate =>
            string.Equals(candidate.Code, Code, StringComparison.Ordinal));

        if (company is null)
        {
            ErrorMessage = "شرکت بیمه یافت نشد.";
            return RedirectToPage("/Admin/Companies");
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

        StatusMessage = active ? "شرکت فعال شد." : "شرکت غیرفعال شد.";
        return RedirectToPage("/Admin/Companies");
    }

    private static string Products(bool offersBody) => offersBody ? "third_party,body" : "third_party";

    private CatalogActor Actor() => new(
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : Guid.Empty,
        User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name);
}
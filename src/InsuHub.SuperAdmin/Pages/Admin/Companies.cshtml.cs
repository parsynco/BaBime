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
    [BindProperty(SupportsGet = true, Name = "p")]
    public int CurrentPage { get; set; } = 1;

    [BindProperty(SupportsGet = true, Name = "pageSize")]
    public int PageSize { get; set; } = 20;

    public InsuHub.SuperAdmin.Infrastructure.PagedResult<InsuranceCompany> PagedCompanies { get; private set; } =
        InsuHub.SuperAdmin.Infrastructure.PagedResult<InsuranceCompany>.Empty();

    public IReadOnlyList<InsuranceCompany> Companies { get; private set; } = [];

    [BindProperty]
    public CompanyInput Input { get; set; } = new();

    [TempData]
    public string? StatusMessage { get; set; }

    [TempData]
    public string? ErrorMessage { get; set; }

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        if (Request.Query.TryGetValue("p", out var __p) && int.TryParse(__p, out var __pi)) CurrentPage = __pi;
        if (Request.Query.TryGetValue("pageSize", out var __s) && int.TryParse(__s, out var __si)) PageSize = __si;
        ViewData["Title"] = "شرکت‌های بیمه | مدیریت InsuHub";
        ViewData["Heading"] = "کاتالوگ شرکت‌های بیمه";
        var all = await catalog.ListCompaniesAsync(cancellationToken).ConfigureAwait(false);
        Companies = all;
        PagedCompanies = InsuHub.SuperAdmin.Infrastructure.PagedResult<InsuranceCompany>.From(all, CurrentPage, PageSize);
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
                Products(Input.InsuranceTypeCodes),
                Input.LogoUrl,
                Input.IsActive,
                null,
                Input.FoundedYear,
                Input.BranchCount,
                Input.UserStars,
                string.Join(',', Input.InsuranceTypeCodes),
                cancellationToken)
            .ConfigureAwait(false);

        SetResult(result, "شرکت بیمه به کاتالوگ اضافه شد.");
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
                company.InsuranceTypes,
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

        SetResult(result, "شرکت بیمه حذف شد (قابل بازیابی از پایگاه داده).");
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

    private static string Products(IEnumerable<string> insuranceTypeCodes) =>
        insuranceTypeCodes.Any(code => string.Equals(code, "body", StringComparison.OrdinalIgnoreCase))
            ? "third_party,body"
            : "third_party";

    private CatalogActor Actor() => new(
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : Guid.Empty,
        User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name);
}

using System.Security.Claims;
using InsuHub.Application.Pricing;
using InsuHub.Domain.Pricing;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace InsuHub.SuperAdmin.Pages.Admin;

[Authorize(Policy = StaffPolicies.PlatformAdmin)]
public sealed class CompaniesEditModel(
    IPlatformCatalogService catalog,
    IInsuranceTypeStore insuranceTypes,
    IWebHostEnvironment environment) : PageModel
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

    public IReadOnlyList<InsuranceType> InsuranceTypeOptions { get; private set; } = [];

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

        InsuranceTypeOptions = (await insuranceTypes.ListAsync(cancellationToken).ConfigureAwait(false))
            .Where(type => type.IsActive || Company.InsuranceTypeList.Contains(type.Code, StringComparer.Ordinal))
            .OrderBy(type => type.Name, StringComparer.Ordinal)
            .ToArray();

        Input = new CompanyInput
        {
            Code = Company.Code,
            Name = Company.Name,
            LogoUrl = Company.LogoUrl,
            FoundedYear = Company.FoundedYear,
            BranchCount = Company.BranchCount,
            UserStars = Company.UserStars,
            IsActive = Company.IsActive,
            InsuranceTypeCodes = Company.InsuranceTypeList.ToList(),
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

        var uploadedLogo = await SaveLogoAsync(GetLogoFile(Input), Code, cancellationToken).ConfigureAwait(false);
        if (uploadedLogo is not null)
        {
            Input.LogoUrl = uploadedLogo;
        }

        var result = await catalog
            .UpdateCompanyAsync(
                Actor(),
                Code,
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
                company.InsuranceTypes,
                cancellationToken)
            .ConfigureAwait(false);

        StatusMessage = active ? "شرکت فعال شد." : "شرکت غیرفعال شد.";
        return RedirectToPage("/Admin/Companies");
    }

    private static string Products(IEnumerable<string> insuranceTypeCodes) =>
        insuranceTypeCodes.Any(code => string.Equals(code, "body", StringComparison.OrdinalIgnoreCase))
            ? "third_party,body"
            : "third_party";

    private static IFormFile? GetLogoFile(CompanyInput input) =>
        input.LogoFile ?? input.LogoUpload ?? input.UploadLogo;

    private async Task<string?> SaveLogoAsync(IFormFile? file, string? code, CancellationToken cancellationToken)
    {
        if (file is null || file.Length == 0)
        {
            return null;
        }

        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (extension is not (".png" or ".jpg" or ".jpeg" or ".svg"))
        {
            ErrorMessage = "فقط فایل‌های PNG، JPG و SVG مجاز هستند.";
            return null;
        }

        if (file.Length > 2 * 1024 * 1024)
        {
            ErrorMessage = "حجم فایل لوگو باید کمتر از ۲ مگابایت باشد.";
            return null;
        }

        var folder = Path.Combine(environment.ContentRootPath, "..", "InsuHub.SuperAdmin", "wwwroot", "uploads", "companies");
        Directory.CreateDirectory(folder);

        var safeCode = string.IsNullOrWhiteSpace(code) ? "company" : code.Trim().ToLowerInvariant();
        var fileName = $"{safeCode}-{Guid.NewGuid():N}{extension}";
        var path = Path.Combine(folder, fileName);

        await using var stream = System.IO.File.Create(path);
        await file.CopyToAsync(stream, cancellationToken).ConfigureAwait(false);

        return $"/uploads/companies/{fileName}";
    }

    private CatalogActor Actor() => new(
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : Guid.Empty,
        User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name);
}

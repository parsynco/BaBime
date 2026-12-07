using System.ComponentModel.DataAnnotations;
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
public sealed class CompaniesCreateModel(
    IPlatformCatalogService catalog,
    IInsuranceTypeStore insuranceTypes,
    IWebHostEnvironment environment) : PageModel
{
    [BindProperty]
    public CompanyInput Input { get; set; } = new();

    [TempData]
    public string? StatusMessage { get; set; }

    [TempData]
    public string? ErrorMessage { get; set; }

    public IReadOnlyList<InsuranceType> InsuranceTypeOptions { get; private set; } = [];

    public void OnGet()
    {
        ViewData["Title"] = "افزودن شرکت بیمه | مدیریت InsuHub";
        ViewData["Heading"] = "افزودن شرکت بیمه";
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        LoadInsuranceTypesAsync().GetAwaiter().GetResult();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        LoadInsuranceTypesAsync().GetAwaiter().GetResult();
        if (!ModelState.IsValid)
        {
            OnGet();
            return Page();
        }

        var uploadedLogo = await SaveLogoAsync(GetLogoFile(Input), null, cancellationToken).ConfigureAwait(false);
        if (uploadedLogo is not null)
        {
            Input.LogoUrl = uploadedLogo;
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

        if (result.Succeeded)
        {
            StatusMessage = "شرکت بیمه به کاتالوگ اضافه شد.";
            return RedirectToPage("/Admin/Companies");
        }

        ErrorMessage = result.ErrorMessage ?? "عملیات انجام نشد.";
        OnGet();
        return Page();
    }

    private async Task LoadInsuranceTypesAsync()
    {
        InsuranceTypeOptions = (await insuranceTypes.ListAsync().ConfigureAwait(false))
            .Where(type => type.IsActive)
            .OrderBy(type => type.Name, StringComparer.Ordinal)
            .ToArray();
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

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
        CancellationToken cancellationToken)
    {
        var result = await catalog
            .UpdateCompanyAsync(Actor(), code, name, Products(body), logoUrl, active, cancellationToken)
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
                cancellationToken)
            .ConfigureAwait(false);

        SetResult(result, active ? "شرکت فعال شد." : "شرکت غیرفعال شد و از نرخ‌گیری کنار می‌رود.");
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

    public sealed class CompanyInput
    {
        [Required(ErrorMessage = "کد شرکت الزامی است.")]
        [StringLength(40, MinimumLength = 2, ErrorMessage = "کد شرکت باید ۲ تا ۴۰ نویسه باشد.")]
        [RegularExpression("^[A-Za-z0-9-]+$", ErrorMessage = "کد شرکت فقط حروف انگلیسی، رقم و خط تیره.")]
        public string Code { get; set; } = string.Empty;

        [Required(ErrorMessage = "نام شرکت الزامی است.")]
        [StringLength(200, MinimumLength = 2, ErrorMessage = "نام شرکت باید ۲ تا ۲۰۰ نویسه باشد.")]
        public string Name { get; set; } = string.Empty;

        [Url(ErrorMessage = "آدرس لوگو باید URL کامل باشد.")]
        [StringLength(500, ErrorMessage = "آدرس لوگو بیش از حد طولانی است.")]
        public string? LogoUrl { get; set; }

        public bool IsActive { get; set; } = true;

        /// <summary>FR-QUOTE-005: the company also offers body liability coverage.</summary>
        public bool OffersBody { get; set; }
    }
}

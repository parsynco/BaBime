using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Security.Claims;
using InsuHub.Application.Pricing;
using InsuHub.Domain.Pricing;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace InsuHub.SuperAdmin.Pages.Admin;

[Authorize(Policy = StaffPolicies.PlatformAdmin)]
public sealed class TariffsCreateModel(
    IPlatformCatalogService catalog,
    PricingOptions pricingOptions) : PageModel
{
    public IReadOnlyList<InsuranceCompany> Companies { get; private set; } = [];

    [BindProperty]
    public TariffInput Input { get; set; } = new();

    [TempData]
    public string? StatusMessage { get; set; }

    [TempData]
    public string? ErrorMessage { get; set; }

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        ViewData["Title"] = "ثبت تعرفه جدید | مدیریت InsuHub";
        ViewData["Heading"] = "ثبت تعرفه جدید";
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";

        Companies = await catalog.ListCompaniesAsync(cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(Input.CompanyCode) && Companies.Count > 0)
        {
            Input.CompanyCode = Companies[0].Code;
        }
        if (Input.Year == 0)
        {
            Input.Year = pricingOptions.TariffYear;
        }
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        if (!DateOnly.TryParseExact(
                Input.EffectiveFrom,
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var effectiveFrom))
        {
            ModelState.AddModelError("Input.EffectiveFrom", "تاریخ اعتبار معتبر نیست.");
        }

        Companies = await catalog.ListCompaniesAsync(cancellationToken).ConfigureAwait(false);

        if (!ModelState.IsValid)
        {
            return Page();
        }

        var result = await catalog
            .CreateTariffAsync(
                Actor(),
                Input.CompanyCode,
                "third_party",
                Input.Year,
                Input.PremiumBase,
                Input.MaxDiscountPercent,
                Input.CommissionPercent,
                effectiveFrom,
                cancellationToken)
            .ConfigureAwait(false);

        if (result.Succeeded)
        {
            StatusMessage = "نسخه جدید تعرفه فعال شد.";
            return RedirectToPage("/Admin/Tariffs");
        }

        ErrorMessage = result.ErrorMessage ?? "ثبت تعرفه انجام نشد.";
        return Page();
    }

    private CatalogActor Actor() => new(
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : Guid.Empty,
        User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name);
}
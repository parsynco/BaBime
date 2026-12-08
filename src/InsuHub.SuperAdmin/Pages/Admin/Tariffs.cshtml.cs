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
public sealed class TariffsModel(
    IPlatformCatalogService catalog,
    PricingOptions pricingOptions) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "p")]
    public int CurrentPage { get; set; } = 1;

    [BindProperty(SupportsGet = true, Name = "pageSize")]
    public int PageSize { get; set; } = 20;

    public InsuHub.SuperAdmin.Infrastructure.PagedResult<Tariff> PagedTariffs { get; private set; } =
        InsuHub.SuperAdmin.Infrastructure.PagedResult<Tariff>.Empty();

    public IReadOnlyList<Tariff> Tariffs { get; private set; } = [];

    public IReadOnlyList<InsuranceCompany> Companies { get; private set; } = [];

    [BindProperty]
    public TariffInput Input { get; set; } = new();

    [TempData]
    public string? StatusMessage { get; set; }

    [TempData]
    public string? ErrorMessage { get; set; }

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        if (Request.Query.TryGetValue("p", out var __p) && int.TryParse(__p, out var __pi)) CurrentPage = __pi;
        if (Request.Query.TryGetValue("pageSize", out var __s) && int.TryParse(__s, out var __si)) PageSize = __si;
        ViewData["Title"] = "تعرفه‌ها | مدیریت InsuHub";
        ViewData["Heading"] = "تعرفه‌های سالانه";
        await LoadAsync(cancellationToken).ConfigureAwait(false);

        if (string.IsNullOrWhiteSpace(Input.CompanyCode) && Companies.Count > 0)
        {
            Input.CompanyCode = Companies[0].Code;
        }

        if (Input.Year == 0)
        {
            Input.Year = pricingOptions.TariffYear;
        }

        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
    }

    public async Task<IActionResult> OnPostCreateAsync(CancellationToken cancellationToken)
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

        if (!ModelState.IsValid)
        {
            await LoadAsync(cancellationToken).ConfigureAwait(false);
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
        }
        else
        {
            ErrorMessage = result.ErrorMessage ?? "ثبت تعرفه انجام نشد.";
        }

        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostToggleAsync(
        Guid id,
        bool active,
        CancellationToken cancellationToken)
    {
        var result = await catalog
            .SetTariffActiveAsync(Actor(), id, active, cancellationToken)
            .ConfigureAwait(false);

        if (result.Succeeded)
        {
            StatusMessage = active ? "تعرفه فعال شد." : "تعرفه غیرفعال شد؛ نرخ adapter مبنای نرخ‌گیری می‌شود.";
        }
        else
        {
            ErrorMessage = result.ErrorMessage ?? "تغییر وضعیت تعرفه انجام نشد.";
        }

        return RedirectToPage();
    }

    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        Tariffs = await catalog.ListTariffsAsync(cancellationToken).ConfigureAwait(false);
        PagedTariffs = InsuHub.SuperAdmin.Infrastructure.PagedResult<Tariff>.From(Tariffs, CurrentPage, PageSize);
        Companies = await catalog.ListCompaniesAsync(cancellationToken).ConfigureAwait(false);
    }

    private CatalogActor Actor() => new(
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : Guid.Empty,
        User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name);
}

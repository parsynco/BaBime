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
        Companies = await catalog.ListCompaniesAsync(cancellationToken).ConfigureAwait(false);
    }

    private CatalogActor Actor() => new(
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : Guid.Empty,
        User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name);

    public sealed class TariffInput
    {
        [Required(ErrorMessage = "شرکت را انتخاب کنید.")]
        public string CompanyCode { get; set; } = string.Empty;

        [Range(1300, 1500, ErrorMessage = "سال تعرفه معتبر نیست.")]
        public int Year { get; set; }

        [Range(1, long.MaxValue, ErrorMessage = "مبلغ پایه باید بزرگ‌تر از صفر باشد.")]
        public long PremiumBase { get; set; }

        [Range(0, 100, ErrorMessage = "سقف تخفیف باید بین ۰ تا ۱۰۰ باشد.")]
        public decimal MaxDiscountPercent { get; set; }

        [Range(0, 100, ErrorMessage = "درصد کمیسیون باید بین ۰ تا ۱۰۰ باشد.")]
        public decimal CommissionPercent { get; set; }

        [Required(ErrorMessage = "تاریخ اعتبار الزامی است.")]
        public string EffectiveFrom { get; set; } = string.Empty;
    }
}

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
public sealed class RuleSetsModel(IPlatformCatalogService catalog) : PageModel
{
    public IReadOnlyList<RuleSetVersion> Versions { get; private set; } = [];

    [BindProperty]
    public RuleSetInput Input { get; set; } = new();

    [BindProperty]
    public DryRunInput DryRun { get; set; } = new();

    public DryRunResult? DryRunResult { get; private set; }

    [TempData]
    public string? StatusMessage { get; set; }

    [TempData]
    public string? ErrorMessage { get; set; }

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        ViewData["Title"] = "RuleSet و Dry Run | مدیریت InsuHub";
        ViewData["Heading"] = "قواعد محاسبه (RuleSet)";
        await LoadAsync(cancellationToken).ConfigureAwait(false);
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
    }

    public async Task<IActionResult> OnPostCreateAsync(CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            await LoadAsync(cancellationToken).ConfigureAwait(false);
            return Page();
        }

        var result = await catalog
            .CreateRuleSetVersionAsync(
                Actor(),
                Input.Code,
                Input.RoundingUnit,
                Input.MaxDiscountPercent,
                Input.DefaultLeviesAmount,
                cancellationToken)
            .ConfigureAwait(false);

        if (result.Succeeded)
        {
            StatusMessage = "نسخه جدید RuleSet فعال شد.";
        }
        else
        {
            ErrorMessage = result.ErrorMessage ?? "ثبت نسخه انجام نشد.";
        }

        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostActivateAsync(
        string code,
        int version,
        CancellationToken cancellationToken)
    {
        var result = await catalog
            .SetRuleSetActiveAsync(Actor(), code, version, active: true, cancellationToken)
            .ConfigureAwait(false);

        if (result.Succeeded)
        {
            StatusMessage = $"نسخه {version} فعال شد.";
        }
        else
        {
            ErrorMessage = result.ErrorMessage ?? "فعال‌سازی نسخه انجام نشد.";
        }

        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostDeactivateAsync(
        string code,
        int version,
        CancellationToken cancellationToken)
    {
        var result = await catalog
            .SetRuleSetActiveAsync(Actor(), code, version, active: false, cancellationToken)
            .ConfigureAwait(false);

        if (result.Succeeded)
        {
            StatusMessage = $"نسخه {version} غیرفعال شد.";
        }
        else
        {
            ErrorMessage = result.ErrorMessage ?? "غیرفعال‌سازی نسخه انجام نشد.";
        }

        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostDryRunAsync(CancellationToken cancellationToken)
    {
        await LoadAsync(cancellationToken).ConfigureAwait(false);

        var (code, version) = ParseSelection(DryRun.RuleSet);
        DryRunResult = await catalog
            .DryRunAsync(
                new DryRunCommand(
                    code,
                    version,
                    DryRun.PremiumBase,
                    DryRun.DiscountPercent,
                    DryRun.ClaimPenaltyPercent,
                    DryRun.ExtrasAmount,
                    DryRun.LeviesAmount),
                cancellationToken)
            .ConfigureAwait(false);

        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        return Page();
    }

    private static (string Code, int? Version) ParseSelection(string? selection)
    {
        var parts = (selection ?? string.Empty).Split(':', StringSplitOptions.TrimEntries);
        var code = parts.Length > 0 && parts[0].Length > 0 ? parts[0] : PricingRuleSet.Baseline.Code;
        var version = parts.Length > 1 && int.TryParse(parts[1], out var parsed) ? parsed : (int?)null;
        return (code, version);
    }

    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        Versions = await catalog.ListRuleSetsAsync(cancellationToken).ConfigureAwait(false);

        if (string.IsNullOrWhiteSpace(Input.Code))
        {
            Input.Code = PricingRuleSet.Baseline.Code;
        }

        if (Input.RoundingUnit <= 0)
        {
            Input.RoundingUnit = PricingRuleSet.Baseline.RoundingUnit;
            Input.MaxDiscountPercent = PricingRuleSet.Baseline.MaxDiscountPercent;
        }

        if (string.IsNullOrWhiteSpace(DryRun.RuleSet) && Versions.Count > 0)
        {
            var active = Versions.FirstOrDefault(version => version.IsActive) ?? Versions[0];
            DryRun.RuleSet = $"{active.Code}:{active.Version}";
        }
    }

    private CatalogActor Actor() => new(
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : Guid.Empty,
        User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name);

    public sealed class RuleSetInput
    {
        [Required(ErrorMessage = "کد RuleSet الزامی است.")]
        [StringLength(60, MinimumLength = 2, ErrorMessage = "کد باید ۲ تا ۶۰ نویسه باشد.")]
        [RegularExpression("^[A-Za-z0-9-]+$", ErrorMessage = "کد فقط حروف انگلیسی، رقم و خط تیره.")]
        public string Code { get; set; } = string.Empty;

        [Range(1, long.MaxValue, ErrorMessage = "واحد گرد کردن باید بزرگ‌تر از صفر باشد.")]
        public long RoundingUnit { get; set; }

        [Range(0, 100, ErrorMessage = "سقف تخفیف باید بین ۰ تا ۱۰۰ باشد.")]
        public decimal MaxDiscountPercent { get; set; }

        [Range(0, long.MaxValue, ErrorMessage = "مبلغ عوارض نمی‌تواند منفی باشد.")]
        public long DefaultLeviesAmount { get; set; }
    }

    public sealed class DryRunInput
    {
        public string RuleSet { get; set; } = string.Empty;

        public long PremiumBase { get; set; } = 40_000_000;

        public decimal DiscountPercent { get; set; } = 30m;

        public decimal ClaimPenaltyPercent { get; set; }

        public long ExtrasAmount { get; set; }

        public long? LeviesAmount { get; set; }
    }
}

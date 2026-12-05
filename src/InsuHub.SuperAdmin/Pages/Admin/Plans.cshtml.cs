using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using InsuHub.Application.Billing;
using InsuHub.Application.Tenancy;
using InsuHub.Domain.Billing;
using InsuHub.Domain.Tenancy;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace InsuHub.SuperAdmin.Pages.Admin;

/// <summary>FR-ADM-006 / FR-BIZ-001: Tenant subscription.</summary>
[Authorize(Policy = StaffPolicies.PlatformAdmin)]
public sealed class PlansModel(
    IPlanService plans,
    ITenantDirectory tenants) : PageModel
{
    public IReadOnlyList<SubscriptionPlan> Plans { get; private set; } = [];

    public IReadOnlyList<Tenant> Tenants { get; private set; } = [];

    public IReadOnlyList<TenantSubscriptionRow> Subscriptions { get; private set; } = [];

    [BindProperty]
    public PlanInputModel Input { get; set; } = new();

    [TempData]
    public string? StatusMessage { get; set; }

    [TempData]
    public string? ErrorMessage { get; set; }

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        ViewData["Title"] = "پلن‌ها و اشتراک | مدیریت InsuHub";
        ViewData["Heading"] = "پلن‌ها و اشتراک";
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

        var result = await plans
            .CreatePlanAsync(ActorEmail(), ActorId(), Input.Code, Input.ToPlanInput(), cancellationToken)
            .ConfigureAwait(false);
        SetResult(result, "پلن جدید ثبت شد.");
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostUpdateAsync(
        string code,
        string name,
        long monthlyPrice,
        long annualPrice,
        int? maxUsers,
        int? maxCasesPerMonth,
        int? ocrQuota,
        int? smsQuota,
        string? modules,
        int quarterlyDiscountPercent,
        int yearlyDiscountPercent,
        CancellationToken cancellationToken)
    {
        var result = await plans
            .UpdatePlanAsync(
                ActorEmail(),
                ActorId(),
                code,
                new PlanInput(
                    name,
                    monthlyPrice,
                    annualPrice,
                    maxUsers,
                    maxCasesPerMonth,
                    ocrQuota,
                    smsQuota,
                    modules,
                    quarterlyDiscountPercent,
                    yearlyDiscountPercent),
                cancellationToken)
            .ConfigureAwait(false);
        SetResult(result, "پلن به‌روزرسانی شد؛ تغییر بدون استقرار اعمال می‌شود.");
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostToggleAsync(
        string code,
        bool active,
        CancellationToken cancellationToken)
    {
        var result = await plans
            .SetPlanActiveAsync(ActorEmail(), ActorId(), code, active, cancellationToken)
            .ConfigureAwait(false);
        SetResult(result, active ? "پلن فعال شد." : "پلن غیرفعال شد و قابل تخصیص جدید نیست.");
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostAssignAsync(
        string? tenantCode,
        string? planCode,
        string? billingPeriod,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(tenantCode) || string.IsNullOrWhiteSpace(planCode))
        {
            ErrorMessage = "کارگزاری و پلن را انتخاب کنید.";
            return RedirectToPage();
        }

        var result = await plans
            .AssignSubscriptionAsync(
                ActorEmail(),
                ActorId(),
                tenantCode,
                planCode,
                billingPeriod ?? BillingPeriods.Monthly,
                cancellationToken)
            .ConfigureAwait(false);
        SetResult(result, "اشتراک tenant ثبت شد.");
        return RedirectToPage();
    }

    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        Plans = await plans.ListPlansAsync(cancellationToken).ConfigureAwait(false);
        Tenants = await tenants.ListAsync(cancellationToken).ConfigureAwait(false);
        var subscriptions = await plans.ListSubscriptionsAsync(cancellationToken).ConfigureAwait(false);
        var tenantNames = Tenants.ToDictionary(
            tenant => tenant.Code,
            tenant => tenant.Branding.DisplayName,
            StringComparer.Ordinal);
        var planNames = Plans.ToDictionary(plan => plan.Code, plan => plan.Name, StringComparer.Ordinal);

        Subscriptions = subscriptions
            .Select(subscription => new TenantSubscriptionRow(
                subscription.TenantCode,
                tenantNames.GetValueOrDefault(subscription.TenantCode, subscription.TenantCode),
                subscription.PlanCode,
                planNames.GetValueOrDefault(subscription.PlanCode, subscription.PlanCode),
                BillingPeriods.DisplayName(subscription.BillingPeriod),
                subscription.StartedAt))
            .ToArray();
    }

    private void SetResult(PlanResult result, string success)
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

    private Guid? ActorId() =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    private string ActorEmail() => User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name ?? "admin";

    public sealed record TenantSubscriptionRow(
        string TenantCode,
        string TenantName,
        string PlanCode,
        string PlanName,
        string PeriodName,
        DateTimeOffset StartedAt);

    public sealed class PlanInputModel
    {
        [Required(ErrorMessage = "کد پلن الزامی است.")]
        [StringLength(40, MinimumLength = 2, ErrorMessage = "کد پلن باید ۲ تا ۴۰ نویسه باشد.")]
        [RegularExpression("^[A-Za-z0-9-]+$", ErrorMessage = "کد پلن فقط حروف انگلیسی، رقم و خط تیره.")]
        public string Code { get; set; } = string.Empty;

        [Required(ErrorMessage = "نام پلن الزامی است.")]
        [StringLength(120, MinimumLength = 2, ErrorMessage = "نام پلن باید ۲ تا ۱۲۰ نویسه باشد.")]
        public string Name { get; set; } = string.Empty;

        [Range(0, long.MaxValue, ErrorMessage = "قیمت ماهانه نمی‌تواند منفی باشد.")]
        public long MonthlyPrice { get; set; }

        [Range(0, long.MaxValue, ErrorMessage = "قیمت سالانه نمی‌تواند منفی باشد.")]
        public long AnnualPrice { get; set; }

        [Range(1, int.MaxValue, ErrorMessage = "سقف کاربر باید بزرگ‌تر از صفر باشد یا خالی (نامحدود).")]
        public int? MaxUsers { get; set; }

        [Range(1, int.MaxValue, ErrorMessage = "سقف پرونده باید بزرگ‌تر از صفر باشد یا خالی (نامحدود).")]
        public int? MaxCasesPerMonth { get; set; }

        public int? OcrQuota { get; set; }

        public int? SmsQuota { get; set; }

        [StringLength(400, ErrorMessage = "فهرست ماژول‌ها بیش از حد طولانی است.")]
        public string? Modules { get; set; }

        [Range(0, 100, ErrorMessage = "تخفیف فصلی باید بین ۰ تا ۱۰۰ درصد باشد.")]
        public int QuarterlyDiscountPercent { get; set; } = 5;

        [Range(0, 100, ErrorMessage = "تخفیف سالانه باید بین ۰ تا ۱۰۰ درصد باشد.")]
        public int YearlyDiscountPercent { get; set; } = 15;

        public PlanInput ToPlanInput() => new(
            Name,
            MonthlyPrice,
            AnnualPrice,
            MaxUsers,
            MaxCasesPerMonth,
            OcrQuota,
            SmsQuota,
            Modules,
            QuarterlyDiscountPercent,
            YearlyDiscountPercent);
    }
}

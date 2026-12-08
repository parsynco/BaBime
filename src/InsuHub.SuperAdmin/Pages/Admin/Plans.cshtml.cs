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
    [BindProperty(SupportsGet = true, Name = "p")]
    public int CurrentPage { get; set; } = 1;
    [BindProperty(SupportsGet = true, Name = "pageSize")]
    public int PageSize { get; set; } = 20;
    [BindProperty(SupportsGet = true, Name = "subsPage")]
    public int SubsPage { get; set; } = 1;

    public InsuHub.SuperAdmin.Infrastructure.PagedResult<SubscriptionPlan> PagedPlans { get; private set; } =
        InsuHub.SuperAdmin.Infrastructure.PagedResult<SubscriptionPlan>.Empty();
    public InsuHub.SuperAdmin.Infrastructure.PagedResult<TenantSubscriptionRow> PagedSubscriptions { get; private set; } =
        InsuHub.SuperAdmin.Infrastructure.PagedResult<TenantSubscriptionRow>.Empty();

    public IReadOnlyList<SubscriptionPlan> Plans { get; private set; } = [];

    public IReadOnlyList<Tenant> Tenants { get; private set; } = [];

    public IReadOnlyList<TenantSubscriptionRow> Subscriptions { get; private set; } = [];

    [BindProperty]
    public PlanFormInput Input { get; set; } = new();

    [TempData]
    public string? StatusMessage { get; set; }

    [TempData]
    public string? ErrorMessage { get; set; }

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        if (Request.Query.TryGetValue("p", out var __p) && int.TryParse(__p, out var __pi)) CurrentPage = __pi;
        if (Request.Query.TryGetValue("pageSize", out var __s) && int.TryParse(__s, out var __si)) PageSize = __si;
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
        PagedPlans = InsuHub.SuperAdmin.Infrastructure.PagedResult<SubscriptionPlan>.From(Plans, CurrentPage, PageSize);
        Tenants = await tenants.ListAsync(cancellationToken).ConfigureAwait(false);
        var subscriptions = await plans.ListSubscriptionsAsync(cancellationToken).ConfigureAwait(false);
        var tenantNames = Tenants.ToDictionary(
            tenant => tenant.Code,
            tenant => tenant.Branding.DisplayName,
            StringComparer.Ordinal);
        var planNames = Plans.ToDictionary(plan => plan.Code, plan => plan.Name, StringComparer.Ordinal);

        var subsList = subscriptions
            .Select(subscription => new TenantSubscriptionRow(
                subscription.TenantCode,
                tenantNames.GetValueOrDefault(subscription.TenantCode, subscription.TenantCode),
                subscription.PlanCode,
                planNames.GetValueOrDefault(subscription.PlanCode, subscription.PlanCode),
                BillingPeriods.DisplayName(subscription.BillingPeriod),
                subscription.StartedAt))
            .ToList();
        Subscriptions = subsList;
        PagedSubscriptions = InsuHub.SuperAdmin.Infrastructure.PagedResult<TenantSubscriptionRow>.From(subsList, SubsPage, PageSize);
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
}

using InsuHub.Application.Billing;
using InsuHub.Application.Tenancy;
using InsuHub.Domain.Tenancy;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace InsuHub.SuperAdmin.Pages.Admin;

[Authorize(Policy = StaffPolicies.PlatformAdmin)]
public sealed class TenantsModel(
    ITenantDirectory tenants,
    ITenantOnboardingStore onboardings,
    ITenantSubscriptionStore subscriptions,
    ISubscriptionPlanStore plans) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "p")]
    public int CurrentPage { get; set; } = 1;
    [BindProperty(SupportsGet = true, Name = "pageSize")]
    public int PageSize { get; set; } = 20;

    public InsuHub.SuperAdmin.Infrastructure.PagedResult<Tenant> PagedTenants { get; private set; } =
        InsuHub.SuperAdmin.Infrastructure.PagedResult<Tenant>.Empty();

    public IReadOnlyList<Tenant> Tenants { get; private set; } = [];

    /// <summary> onboarding (T1..T8 FR-ADM-001).</summary>
    public static int OnboardingTotalSteps => 8;

    /// <summary> onboarding per tenant (FR-ADM-001).</summary>
    public IReadOnlyDictionary<string, int> OnboardingSteps { get; private set; } =
        new Dictionary<string, int>(StringComparer.Ordinal);

    /// <summary> per tenant (FR-BIZ-001).</summary>
    public IReadOnlyDictionary<string, string> PlanNames { get; private set; } =
        new Dictionary<string, string>(StringComparer.Ordinal);

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        if (Request.Query.TryGetValue("p", out var __p) && int.TryParse(__p, out var __pi)) CurrentPage = __pi;
        if (Request.Query.TryGetValue("pageSize", out var __s) && int.TryParse(__s, out var __si)) PageSize = __si;
        ViewData["Title"] = "کارگزاری‌ها | مدیریت InsuHub";
        ViewData["Heading"] = "کارگزاری‌ها";
        Tenants = await tenants.ListAsync(cancellationToken);
        PagedTenants = InsuHub.SuperAdmin.Infrastructure.PagedResult<Tenant>.From(Tenants, CurrentPage, PageSize);

        var codes = Tenants.Select(tenant => tenant.Code).ToArray();
        var onboardingRows = await onboardings
            .ListByTenantCodesAsync(codes, cancellationToken)
            .ConfigureAwait(false);
        OnboardingSteps = onboardingRows.ToDictionary(
            row => row.Key,
            row => row.Value.CompletedStepCount,
            StringComparer.Ordinal);

        var subscriptionsByTenant = (await subscriptions.ListAsync(cancellationToken).ConfigureAwait(false))
            .ToDictionary(subscription => subscription.TenantCode, StringComparer.Ordinal);
        var planNames = (await plans.ListAsync(cancellationToken).ConfigureAwait(false))
            .ToDictionary(plan => plan.Code, plan => plan.Name, StringComparer.Ordinal);
        PlanNames = subscriptionsByTenant.Values
            .Where(subscription => planNames.ContainsKey(subscription.PlanCode))
            .ToDictionary(
                subscription => subscription.TenantCode,
                subscription => planNames[subscription.PlanCode],
                StringComparer.Ordinal);

        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
    }
}

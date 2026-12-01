using Babimeh.Application.Billing;
using Babimeh.Application.Tenancy;
using Babimeh.Domain.Tenancy;
using Babimeh.Web.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Babimeh.Web.Pages.Admin;

[Authorize(Policy = StaffPolicies.PlatformAdmin)]
public sealed class TenantsModel(
    ITenantDirectory tenants,
    ITenantOnboardingStore onboardings,
    ITenantSubscriptionStore subscriptions,
    ISubscriptionPlanStore plans) : PageModel
{
    public IReadOnlyList<Tenant> Tenants { get; private set; } = [];

    /// <summary> onboarding (T1..T8 FR-ADM-001).</summary>
    public int OnboardingTotalSteps => 8;

    /// <summary> onboarding per tenant (FR-ADM-001).</summary>
    public IReadOnlyDictionary<string, int> OnboardingSteps { get; private set; } =
        new Dictionary<string, int>(StringComparer.Ordinal);

    /// <summary> per tenant (FR-BIZ-001).</summary>
    public IReadOnlyDictionary<string, string> PlanNames { get; private set; } =
        new Dictionary<string, string>(StringComparer.Ordinal);

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        ViewData["Title"] = "کارگزاری‌ها | مدیریت بابیمه";
        ViewData["Heading"] = "کارگزاری‌ها";
        Tenants = await tenants.ListAsync(cancellationToken);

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

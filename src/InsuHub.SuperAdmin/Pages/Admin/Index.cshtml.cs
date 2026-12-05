using System.Security.Claims;
using InsuHub.Application.Auditing;
using InsuHub.Application.Billing;
using InsuHub.Application.Common;
using InsuHub.Application.Identity;
using InsuHub.Application.Reporting;
using InsuHub.Application.Tenancy;
using InsuHub.Domain.Billing;
using InsuHub.Domain.Identity;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace InsuHub.SuperAdmin.Pages.Admin;

public sealed class IndexModel(
    ITenantDirectory tenants,
    IStaffDirectory staff,
    IAuditLog audit,
    ITenantDashboardService dashboard,
    IPlanService plans,
    IInvoiceStore invoices,
    IReportService reports,
    ITenantContext tenantContext) : PageModel
{
    public int TenantCount { get; private set; }

    /// <summary> Platform admin null.</summary>
    public TenantDashboardMetrics? Metrics { get; private set; }

    /// <summary> (FR-BIZ-001) Platform admin null.</summary>
    public SubscriptionPlan? CurrentPlan { get; private set; }

    public TenantSubscription? Subscription { get; private set; }

    /// <summary> (FR-BIZ-003/004).</summary>
    public PlanUsage? Usage { get; private set; }

    public int StaffCount { get; private set; }

    public int ActiveTenantCount { get; private set; }

    public long PlatformRevenueThisMonth { get; private set; }

    public int IntegrationErrorCount { get; private set; }

    public string ScopeName { get; private set; } = "پنل مدیریت";

    public string RoleLabel { get; private set; } = string.Empty;

    public IReadOnlyList<AuditRecord> RecentAudit { get; private set; } = [];

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        ViewData["Title"] = "داشبورد مدیریت | InsuHub";
        ViewData["Heading"] = "داشبورد";

        var role = User.FindFirstValue(StaffClaims.Role) ?? string.Empty;
        RoleLabel = StaffRoles.DisplayName(role);

        var allTenants = await tenants.ListAsync(cancellationToken);
        if (tenantContext.IsPlatformAdmin)
        {
            TenantCount = allTenants.Count;
            ActiveTenantCount = allTenants.Count(tenant => tenant.IsActive);
            ScopeName = "کل پلتفرم";

            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            var monthStart = new DateOnly(today.Year, today.Month, 1);
            var allInvoices = await invoices.ListAsync(null, cancellationToken);
            PlatformRevenueThisMonth = allInvoices
                .Where(invoice => invoice.Status == SubscriptionInvoiceStatus.Paid
                    && DateOnly.FromDateTime(invoice.IssuedAt.UtcDateTime) >= monthStart)
                .Sum(invoice => invoice.TotalAmount);
            var health = await reports
                .GetIntegrationHealthAsync(monthStart, today, cancellationToken)
                .ConfigureAwait(false);
            IntegrationErrorCount = health.Failed + health.Unavailable;
        }
        else
        {
            var current = allTenants.FirstOrDefault(
                tenant => tenant.Code == tenantContext.TenantCode);
            TenantCount = current is null ? 0 : 1;
            ScopeName = current?.Branding.DisplayName ?? "کارگزاری";
        }

        StaffCount = await staff.CountAsync(cancellationToken);
        RecentAudit = await audit.RecentAsync(6, cancellationToken);

        if (!tenantContext.IsPlatformAdmin && tenantContext.TenantCode is { Length: > 0 } tenantCode)
        {
            Metrics = await dashboard.GetAsync(tenantCode, cancellationToken);
            Subscription = await plans.GetSubscriptionAsync(tenantCode, cancellationToken);
            Usage = await plans.GetUsageAsync(tenantCode, cancellationToken);
            if (Subscription is not null)
            {
                CurrentPlan = (await plans.ListPlansAsync(cancellationToken))
                    .FirstOrDefault(plan => string.Equals(plan.Code, Subscription.PlanCode, StringComparison.Ordinal));
            }
        }

        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
    }
}

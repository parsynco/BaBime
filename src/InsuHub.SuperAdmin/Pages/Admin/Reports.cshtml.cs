using System.Globalization;
using System.Security.Claims;
using System.Text;
using InsuHub.Application.Pricing;
using InsuHub.Application.Reporting;
using InsuHub.Application.Tenancy;
using InsuHub.Domain.Identity;
using InsuHub.Domain.Orders;
using InsuHub.Domain.Pricing;
using InsuHub.Domain.Tenancy;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace InsuHub.SuperAdmin.Pages.Admin;

/// <summary>
/// FR-REP-001..007: / /
/// / (Platform admin)
/// </summary>
[Authorize(Policy = StaffPolicies.AuditReader)]
public sealed class ReportsModel(
    IReportService reports,
    ITenantDirectory tenants,
    IInsuranceCompanyStore companies) : PageModel
{
    public const int PageSize = 20;

    [BindProperty(SupportsGet = true)]
    public string? Tenant { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? From { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? Until { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? Status { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? Company { get; set; }

    [BindProperty(SupportsGet = true)]
    public int PageNumber { get; set; } = 1;

    public string TenantCode { get; private set; } = string.Empty;

    public string TenantName { get; private set; } = string.Empty;

    public bool IsPlatformAdmin => User.IsInRole(StaffRoles.PlatformAdmin);

    public IReadOnlyList<Tenant> Tenants { get; private set; } = [];

    public IReadOnlyList<InsuranceCompany> Companies { get; private set; } = [];

    public IReadOnlyList<(string Value, string Label)> StatusOptions { get; private set; } = [];

    public CaseReportPage Report { get; private set; } =
        new([], 0, 0, 0, 1, PageSize);

    public ReliabilityReport Reliability { get; private set; } =
        new(0, 0, 0, 0, []);

    public ConversionFunnel Funnel { get; private set; } = new(0, 0, 0, 0, 0);

    public ExpertPerformanceReport ExpertPerformance { get; private set; } = new([], 0);

    public UsageBillingReport UsageBilling { get; private set; } =
        new(string.Empty, null, null, null, null, 0, null, 0, null, 0, null, 0, null, 0, 0, 0, []);

    public PlatformReport Platform { get; private set; } =
        new(default, default, default, default, [], 0, 0, 0, 0, 0, 0);

    public DateOnly FromDate { get; private set; }

    public DateOnly UntilDate { get; private set; }


    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        var tenant = await ResolveTenantAsync(cancellationToken).ConfigureAwait(false);
        if (tenant is null)
        {
            return NotFound();
        }

        if (IsPlatformAdmin)
        {
            Tenants = await tenants.ListAsync(cancellationToken).ConfigureAwait(false);
        }

        Companies = (await companies.ListAsync(cancellationToken).ConfigureAwait(false))
            .Where(company => company.IsActive)
            .OrderBy(company => company.Name, StringComparer.Ordinal)
            .ToArray();

        StatusOptions = new[]
        {
            ("draft", OrderStatusLabels.Of("draft")),
            ("pending_payment", OrderStatusLabels.Of("pending_payment")),
            ("paid", OrderStatusLabels.Of("paid")),
            ("pending_review", OrderStatusLabels.Of("pending_review")),
            ("pending_documents", OrderStatusLabels.Of("pending_documents")),
            ("issuing", OrderStatusLabels.Of("issuing")),
            ("issued", OrderStatusLabels.Of("issued")),
            ("rejected", OrderStatusLabels.Of("rejected")),
            ("cancelled", OrderStatusLabels.Of("cancelled")),
        };

        TenantCode = tenant.Code;
        TenantName = tenant.Branding.DisplayName;

        LoadRange();

        var filter = BuildFilter();
        Report = await reports
            .GetCaseReportAsync(filter, Math.Max(PageNumber, 1), PageSize, cancellationToken)
            .ConfigureAwait(false);
        Reliability = await reports
            .GetReliabilityAsync(tenant.Code, FromDate, UntilDate, cancellationToken)
            .ConfigureAwait(false);
        Funnel = await reports
            .GetFunnelAsync(tenant.Code, FromDate, UntilDate, cancellationToken)
            .ConfigureAwait(false);
        ExpertPerformance = await reports
            .GetExpertPerformanceAsync(tenant.Code, FromDate, UntilDate, cancellationToken)
            .ConfigureAwait(false);
        UsageBilling = await reports
            .GetUsageBillingAsync(tenant.Code, FromDate, UntilDate, cancellationToken)
            .ConfigureAwait(false);

        if (IsPlatformAdmin)
        {
            Platform = await reports
                .GetPlatformReportAsync(FromDate, UntilDate, cancellationToken)
                .ConfigureAwait(false);
        }

        ViewData["Title"] = $"گزارش‌ها | {TenantName}";
        ViewData["Heading"] = "گزارش‌های عملیاتی";
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        return Page();
    }

    public async Task<IActionResult> OnGetExportCsvAsync(CancellationToken cancellationToken)
    {
        var tenant = await ResolveTenantAsync(cancellationToken).ConfigureAwait(false);
        if (tenant is null)
        {
            return NotFound();
        }

        TenantCode = tenant.Code;
        LoadRange();

        var csv = await reports
            .ExportCasesCsvAsync(ActorEmail(), ActorId(), BuildFilter(), cancellationToken)
            .ConfigureAwait(false);

        return Csv(csv, $"cases-{tenant.Code}-{FromDate:yyyyMMdd}-{UntilDate:yyyyMMdd}.csv");
    }

    public async Task<IActionResult> OnGetExportUsageCsvAsync(CancellationToken cancellationToken)
    {
        var tenant = await ResolveTenantAsync(cancellationToken).ConfigureAwait(false);
        if (tenant is null)
        {
            return NotFound();
        }

        TenantCode = tenant.Code;
        LoadRange();

        var csv = await reports
            .ExportUsageCsvAsync(ActorEmail(), ActorId(), tenant.Code, FromDate, UntilDate, cancellationToken)
            .ConfigureAwait(false);

        return Csv(csv, $"usage-{tenant.Code}-{FromDate:yyyyMMdd}-{UntilDate:yyyyMMdd}.csv");
    }

    /// <summary>FR-REP-006 Platform admin tenant.</summary>
    public async Task<IActionResult> OnGetExportPlatformCsvAsync(CancellationToken cancellationToken)
    {
        if (!IsPlatformAdmin)
        {
            return Forbid();
        }

        LoadRange();

        var csv = await reports
            .ExportPlatformCsvAsync(ActorEmail(), ActorId(), FromDate, UntilDate, cancellationToken)
            .ConfigureAwait(false);

        return Csv(csv, $"platform-{FromDate:yyyyMMdd}-{UntilDate:yyyyMMdd}.csv");
    }

    private CaseReportFilter BuildFilter() =>
        new(TenantCode, FromDate, UntilDate, Status, Company);

    private string ActorEmail() =>
        User.FindFirstValue(ClaimTypes.Email)
            ?? User.Identity?.Name
            ?? "unknown";

    private Guid? ActorId() =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    /// <summary>BOM Excel.</summary>
    private FileContentResult Csv(string csv, string fileName)
    {
        var bytes = Encoding.UTF8.GetPreamble()
            .Concat(Encoding.UTF8.GetBytes(csv))
            .ToArray();
        return File(bytes, "text/csv; charset=utf-8", fileName);
    }

    /// <summary>
    ///: tenant
    /// Platform admin `tenant`.
    /// </summary>
    private async Task<Tenant?> ResolveTenantAsync(CancellationToken cancellationToken)
    {
        var requested = IsPlatformAdmin
            ? Tenant
            : User.FindFirstValue(StaffClaims.TenantCode);

        var all = await tenants.ListAsync(cancellationToken).ConfigureAwait(false);

        if (string.IsNullOrWhiteSpace(requested))
        {
            return IsPlatformAdmin && all.Count > 0 ? all[0] : null;
        }

        var code = Domain.Tenancy.Tenant.NormalizeCode(requested);
        return all.FirstOrDefault(tenant => tenant.Code == code);
    }

    private void LoadRange()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var from = ParseDate(From) ?? today.AddDays(-29);
        var until = ParseDate(Until) ?? today;

        if (from > until)
        {
            (from, until) = (until, from);
        }

        FromDate = from;
        UntilDate = until;
    }

    private static DateOnly? ParseDate(string? value) =>
        DateOnly.TryParseExact(
            value?.Trim(),
            "yyyy-MM-dd",
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out var parsed)
            ? parsed
            : null;
}

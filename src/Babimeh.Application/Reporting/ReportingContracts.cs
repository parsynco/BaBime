using Babimeh.Domain.Billing;
using Babimeh.Domain.Orders;

namespace Babimeh.Application.Reporting;

/// <summary>Persian order status label for report and CSV.</summary>
public static class OrderStatusLabels
{
    public static string Of(OrderStatus status) => status switch
    {
        OrderStatus.Draft => "پیش‌نویس",
        OrderStatus.PendingPayment => "در انتظار پرداخت",
        OrderStatus.Paid => "پرداخت‌شده",
        OrderStatus.Cancelled => "لغو‌شده",
        OrderStatus.PendingReview => "نیازمند بررسی کارشناس",
        OrderStatus.Issuing => "در حال صدور",
        OrderStatus.Issued => "بیمه‌نامه صادر شد",
        OrderStatus.PendingDocuments => "منتظر مدارک",
        OrderStatus.Rejected => "رد‌شده",
        _ => status.ToString(),
    };
}

/// <summary>
/// Case report filter (FR-REP-001): creation date range (UTC), order status, and
///. tenant tenant.
/// </summary>
public sealed record CaseReportFilter(
    string TenantCode,
    DateOnly From,
    DateOnly To,
    string? Status = null,
    string? CompanyCode = null);

public sealed record CaseReportRow(
    long OrderNo,
    string CompanyCode,
    string CompanyName,
    string Status,
    string StatusLabel,
    long TotalAmount,
    DateTimeOffset CreatedAt);

public sealed record CaseReportPage(
    IReadOnlyList<CaseReportRow> Rows,
    int TotalCount,
    int IssuedCount,
    long IssuedAmount,
    int Page,
    int PageSize)
{
    public int PageCount => TotalCount == 0
        ? 1
        : ((TotalCount - 1) / PageSize) + 1;

    public bool HasPrevious => Page > 1;

    public bool HasNext => Page < PageCount;
}

public sealed record ServiceReliability(
    string Kind,
    string Label,
    int Total,
    int Success,
    int Unavailable,
    int Failed)
{
    public int? SuccessPercent => Total == 0
        ? null
        : (int)Math.Round(100m * Success / Total, MidpointRounding.AwayFromZero);
}

/// <summary> / (FR-REP-004).</summary>
public sealed record ReliabilityReport(
    int Inquiries,
    int Approved,
    int Referred,
    int Rejected,
    IReadOnlyList<ServiceReliability> Services);

/// <summary>FR-ADM-009: platform-wide integration outcome counts for the last 24 hours.</summary>
public sealed record IntegrationHealthReport(
    IReadOnlyList<ServiceReliability> Services,
    int Failed,
    int Unavailable,
    DateTimeOffset GeneratedAt);

/// <summary>
/// (FR-REP-003):
///..
/// </summary>
public sealed record ConversionFunnel(int Inquiries, int Quoted, int Ordered, int Paid, int Issued)
{
    public int? QuotedPercent => PercentOf(Quoted);

    public int? OrderedPercent => PercentOf(Ordered);

    public int? PaidPercent => PercentOf(Paid);

    public int? IssuedPercent => PercentOf(Issued);

    private int? PercentOf(int value) => Inquiries == 0
        ? null
        : (int)Math.Round(100m * value / Inquiries, MidpointRounding.AwayFromZero);
}

/// <summary> (FR-REP-002) UTC.</summary>
public sealed record ExpertPerformanceRow(
    Guid ExpertId,
    string ExpertName,
    int Assigned,
    int Issued,
    int Rejected,
    int SlaBreached,
    int Decided,
    long? AverageDecisionMinutes);

/// <summary> (FR-REP-002).</summary>
public sealed record ExpertPerformanceReport(
    IReadOnlyList<ExpertPerformanceRow> Experts,
    int UnassignedPending);

/// <summary>.</summary>
public static class GrowthPercent
{
    public static int? Of(int current, int previous) => previous == 0
        ? null
        : (int)Math.Round(100m * (current - previous) / previous, MidpointRounding.AwayFromZero);

    public static long? Of(long current, long previous) => previous == 0
        ? null
        : (long)Math.Round(100m * (current - previous) / previous, MidpointRounding.AwayFromZero);
}

/// <summary> Plan usage (FR-REP-005).</summary>
public sealed record UsageInvoiceRow(
    string InvoiceNo,
    string PlanName,
    string BillingPeriod,
    string BillingPeriodLabel,
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    long SubscriptionAmount,
    long ConsumptionAmount,
    long AddOnAmount,
    long VatAmount,
    long TotalAmount,
    DateTimeOffset IssuedAt);

/// <summary>
/// Plan usage and billing (FR-REP-005): /
///..
///.
/// </summary>
public sealed record UsageBillingReport(
    string TenantCode,
    string? PlanName,
    string? BillingPeriod,
    string? BillingPeriodLabel,
    long? PeriodPrice,
    int ActiveUsers,
    int? MaxUsers,
    int CasesThisMonth,
    int? MaxCasesPerMonth,
    int OcrUsed,
    int? OcrQuota,
    int SmsUsed,
    int? SmsQuota,
    long InvoicedSubscription,
    long InvoicedVat,
    long InvoicedTotal,
    IReadOnlyList<UsageInvoiceRow> Invoices)
{
    public bool HasSubscription => PlanName is not null;

    public int? UsersPercent => MaxUsers is { } max and > 0
        ? (int)Math.Round(100m * ActiveUsers / max, MidpointRounding.AwayFromZero)
        : null;

    public int? CasesPercent => MaxCasesPerMonth is { } max and > 0
        ? (int)Math.Round(100m * CasesThisMonth / max, MidpointRounding.AwayFromZero)
        : null;

    public bool UsersAtLimit => MaxUsers is { } max && ActiveUsers >= max;

    public bool CasesAtLimit => MaxCasesPerMonth is { } max && CasesThisMonth >= max;

    public bool OcrAtLimit => OcrQuota is { } max && OcrUsed >= max;

    public bool SmsAtLimit => SmsQuota is { } max && SmsUsed >= max;

    public int? OcrPercent => Percent(OcrUsed, OcrQuota);

    public int? SmsPercent => Percent(SmsUsed, SmsQuota);

    private static int? Percent(int used, int? max) => max is { } limit and > 0
        ? (int)Math.Round(100m * used / limit, MidpointRounding.AwayFromZero)
        : null;
}

/// <summary>
/// (FR-REP-006): / /
/// (). PII.
/// </summary>
public sealed record PlatformTenantRow(
    string TenantCode,
    string TenantName,
    string? PlanName,
    int ActiveUsers,
    int Cases,
    int Issued,
    long IssuedAmount,
    long Revenue,
    int PreviousCases,
    long PreviousRevenue)
{
    public int? CasesGrowthPercent => GrowthPercent.Of(Cases, PreviousCases);

    public long? RevenueGrowthPercent => GrowthPercent.Of(Revenue, PreviousRevenue);
}

/// <summary>
/// (FR-REP-006):
///. Platform admin tenant.
/// </summary>
public sealed record PlatformReport(
    DateOnly From,
    DateOnly To,
    DateOnly PreviousFrom,
    DateOnly PreviousTo,
    IReadOnlyList<PlatformTenantRow> Tenants,
    int TotalCases,
    int TotalIssued,
    long TotalIssuedAmount,
    long TotalRevenue,
    int PreviousTotalCases,
    long PreviousTotalRevenue)
{
    public int? CasesGrowthPercent => GrowthPercent.Of(TotalCases, PreviousTotalCases);

    public long? RevenueGrowthPercent => GrowthPercent.Of(TotalRevenue, PreviousTotalRevenue);
}

/// <summary>
/// (FR-REP-001/004/007) /
/// (FR-REP-005/006). CSV audit.
/// </summary>
public interface IReportService
{
    Task<CaseReportPage> GetCaseReportAsync(
        CaseReportFilter filter,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default);

    Task<ReliabilityReport> GetReliabilityAsync(
        string tenantCode,
        DateOnly from,
        DateOnly until,
        CancellationToken cancellationToken = default);

    /// <summary>FR-ADM-009/013: platform integration errors used by the health dashboard.</summary>
    Task<IntegrationHealthReport> GetIntegrationHealthAsync(
        DateOnly from,
        DateOnly until,
        CancellationToken cancellationToken = default);

    /// <summary> → → → → (FR-REP-003).</summary>
    Task<ConversionFunnel> GetFunnelAsync(
        string tenantCode,
        DateOnly from,
        DateOnly until,
        CancellationToken cancellationToken = default);

    /// <summary> (FR-REP-002).</summary>
    Task<ExpertPerformanceReport> GetExpertPerformanceAsync(
        string tenantCode,
        DateOnly from,
        DateOnly until,
        CancellationToken cancellationToken = default);

    /// <summary>Plan usage and billing (FR-REP-005).</summary>
    Task<UsageBillingReport> GetUsageBillingAsync(
        string tenantCode,
        DateOnly from,
        DateOnly until,
        CancellationToken cancellationToken = default);

    /// <summary> (FR-REP-006).</summary>
    Task<PlatformReport> GetPlatformReportAsync(
        DateOnly from,
        DateOnly until,
        CancellationToken cancellationToken = default);

    /// <summary>CSV + `report.export` audit.</summary>
    Task<string> ExportCasesCsvAsync(
        string actorEmail,
        Guid? actorId,
        CaseReportFilter filter,
        CancellationToken cancellationToken = default);

    /// <summary>CSV (FR-REP-005) + audit.</summary>
    Task<string> ExportUsageCsvAsync(
        string actorEmail,
        Guid? actorId,
        string tenantCode,
        DateOnly from,
        DateOnly until,
        CancellationToken cancellationToken = default);

    /// <summary>CSV (FR-REP-006) + audit.</summary>
    Task<string> ExportPlatformCsvAsync(
        string actorEmail,
        Guid? actorId,
        DateOnly from,
        DateOnly until,
        CancellationToken cancellationToken = default);
}

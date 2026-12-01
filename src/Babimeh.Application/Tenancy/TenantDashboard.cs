namespace Babimeh.Application.Tenancy;

/// <summary>
/// (FR-TNT-001). « » UTC
///.
/// </summary>
public sealed record TenantDashboardMetrics(
    int InquiriesToday,
    int OrdersToday,
    int InquiriesLast30Days,
    int ConversionPercent,
    int PendingOrders,
    int PendingDocumentsOrders,
    int PendingDiscountTransfers,
    int PendingDiscountDocuments,
    int ActiveStaff,
    DateTimeOffset GeneratedAt);

public interface ITenantDashboardService
{
    Task<TenantDashboardMetrics> GetAsync(string tenantCode, CancellationToken cancellationToken = default);
}

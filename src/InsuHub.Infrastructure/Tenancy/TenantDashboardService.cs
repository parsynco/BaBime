using InsuHub.Application.DiscountTransfers;
using InsuHub.Application.Identity;
using InsuHub.Application.Inquiries;
using InsuHub.Application.Orders;
using InsuHub.Application.Tenancy;
using InsuHub.Domain.DiscountTransfers;
using InsuHub.Domain.Orders;

namespace InsuHub.Infrastructure.Tenancy;

/// <summary>
/// (FR-TNT-001):
/// →.
/// tenant.
/// </summary>
public sealed class TenantDashboardService(
    IInquiryStore inquiries,
    IOrderStore orders,
    IDiscountTransferStore discountTransfers,
    IStaffDirectory staff,
    TimeProvider timeProvider) : ITenantDashboardService
{
    private const int ConvertedOrderWindowDays = 30;

    public async Task<TenantDashboardMetrics> GetAsync(
        string tenantCode,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantCode);

        var now = timeProvider.GetUtcNow();
        var today = now.UtcDateTime.Date;
        var windowStart = now.AddDays(-ConvertedOrderWindowDays);

        var tenantInquiries = await inquiries
            .ListForTenantAsync(tenantCode, cancellationToken)
            .ConfigureAwait(false);
        var tenantOrders = await orders
            .ListForTenantAsync(tenantCode, cancellationToken)
            .ConfigureAwait(false);
        var tenantTransfers = await discountTransfers
            .ListForTenantAsync(tenantCode, cancellationToken)
            .ConfigureAwait(false);
        var tenantStaff = await staff
            .ListForTenantAsync(tenantCode, cancellationToken)
            .ConfigureAwait(false);

        var inquiriesToday = tenantInquiries.Count(i => i.CreatedAt.UtcDateTime.Date == today);
        var ordersToday = tenantOrders.Count(o => o.CreatedAt.UtcDateTime.Date == today);

        var recentInquiries = tenantInquiries
            .Where(i => i.CreatedAt >= windowStart)
            .Select(i => i.Id)
            .ToHashSet();
        var recentOrders = tenantOrders.Where(o => o.CreatedAt >= windowStart).ToArray();

        // « ».
        var converted = recentOrders
            .Where(o => o.Status is OrderStatus.Paid or OrderStatus.Issuing or OrderStatus.Issued
                or OrderStatus.PendingReview or OrderStatus.PendingDocuments)
            .Select(o => o.InquiryId)
            .Where(recentInquiries.Contains)
            .Distinct()
            .Count();

        var conversionPercent = recentInquiries.Count == 0
            ? 0
            : (int)Math.Round(100m * converted / recentInquiries.Count, MidpointRounding.AwayFromZero);

        var pendingOrders = tenantOrders.Count(o =>
            o.Status is OrderStatus.PendingReview or OrderStatus.PendingDocuments);
        var pendingDocumentsOrders = tenantOrders.Count(o => o.Status == OrderStatus.PendingDocuments);

        var pendingTransfers = tenantTransfers.Count(t =>
            t.Status is DiscountTransferStatus.PendingReview or DiscountTransferStatus.PendingDocuments);
        var pendingTransferDocuments = tenantTransfers.Count(t =>
            t.Status == DiscountTransferStatus.PendingDocuments);

        return new TenantDashboardMetrics(
            inquiriesToday,
            ordersToday,
            recentInquiries.Count,
            Math.Clamp(conversionPercent, 0, 100),
            pendingOrders,
            pendingDocumentsOrders,
            pendingTransfers,
            pendingTransferDocuments,
            tenantStaff.Count(user => user.IsActive),
            now);
    }
}

using InsuHub.Application.Billing;
using InsuHub.Application.Common;
using InsuHub.Application.Orders;
using InsuHub.Domain.Billing;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Mvc;

namespace InsuHub.Web.Api;

public static class SettlementEndpoints
{
    public static IEndpointRouteBuilder MapSettlementEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/admin/settlement")
            .RequireAuthorization(StaffPolicies.Finance);

        group.MapGet("/report", async (
            string tenantCode,
            ITenantContext tenantContext,
            IInvoiceService invoices,
            IPaymentReconciliationService reconciliation,
            CancellationToken cancellationToken) =>
        {
            var resolvedTenant = ResolveTenantCode(tenantCode, tenantContext);
            if (resolvedTenant is null)
            {
                return Results.Forbid();
            }

            var report = await reconciliation.ReconcileAsync(resolvedTenant, cancellationToken).ConfigureAwait(false);
            var invoiceList = await invoices.ListAsync(resolvedTenant, cancellationToken).ConfigureAwait(false);

            var paidTotal = invoiceList.Where(i => i.Status == SubscriptionInvoiceStatus.Paid).Sum(i => i.TotalAmount);
            var issuedTotal = invoiceList.Where(i => i.Status == SubscriptionInvoiceStatus.Issued).Sum(i => i.TotalAmount);

            return Results.Ok(new
            {
                tenantCode = resolvedTenant,
                reconciliation = new
                {
                    Scanned = report.Scanned,
                    Verified = report.Verified,
                    StillPending = report.StillPending,
                    Failed = report.Failed,
                },
                invoices = new
                {
                    paidTotal,
                    issuedTotal,
                    count = invoiceList.Count,
                },
            });
        });

        return app;
    }

    private static string? ResolveTenantCode(string? requestedTenantCode, ITenantContext tenantContext)
    {
        if (tenantContext.IsPlatformAdmin)
        {
            return string.IsNullOrWhiteSpace(requestedTenantCode)
                ? null
                : requestedTenantCode.Trim().ToLowerInvariant();
        }

        if (string.IsNullOrWhiteSpace(tenantContext.TenantCode))
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(requestedTenantCode))
        {
            return tenantContext.TenantCode;
        }

        var requested = requestedTenantCode.Trim().ToLowerInvariant();
        return string.Equals(requested, tenantContext.TenantCode, StringComparison.Ordinal)
            ? tenantContext.TenantCode
            : null;
    }
}

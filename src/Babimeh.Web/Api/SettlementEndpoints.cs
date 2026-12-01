using Babimeh.Application.Billing;
using Babimeh.Application.Orders;
using Babimeh.Domain.Billing;
using Babimeh.Web.Auth;
using Microsoft.AspNetCore.Mvc;

namespace Babimeh.Web.Api;

public static class SettlementEndpoints
{
    public static IEndpointRouteBuilder MapSettlementEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/admin/settlement")
            .RequireAuthorization(StaffPolicies.Finance);

        group.MapGet("/report", async (
            string tenantCode,
            IInvoiceService invoices,
            IPaymentReconciliationService reconciliation,
            CancellationToken cancellationToken) =>
        {
            var report = await reconciliation.ReconcileAsync(tenantCode, cancellationToken).ConfigureAwait(false);
            var invoiceList = await invoices.ListAsync(tenantCode, cancellationToken).ConfigureAwait(false);

            var paidTotal = invoiceList.Where(i => i.Status == SubscriptionInvoiceStatus.Paid).Sum(i => i.TotalAmount);
            var issuedTotal = invoiceList.Where(i => i.Status == SubscriptionInvoiceStatus.Issued).Sum(i => i.TotalAmount);

            return Results.Ok(new
            {
                tenantCode,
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
}

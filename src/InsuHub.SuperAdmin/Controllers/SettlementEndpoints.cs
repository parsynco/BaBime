using InsuHub.Application.Billing;
using InsuHub.Application.Common;
using InsuHub.Application.Orders;
using InsuHub.Domain.Billing;
using InsuHub.Domain.Orders;
using InsuHub.Infrastructure.Orders;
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
            IPaymentGateway gateway,
            IPaymentStore payments,
            IOrderStore orders,
            [FromServices] ZarinPalOptions zarinPal,
            CancellationToken cancellationToken) =>
        {
            var resolvedTenant = ResolveTenantCode(tenantCode, tenantContext);
            if (resolvedTenant is null)
            {
                return Results.Forbid();
            }

            // Live gateway sweep first (FR-PAY-003): marks paid, triggers issuance.
            var report = await reconciliation.ReconcileAsync(resolvedTenant, cancellationToken).ConfigureAwait(false);

            var invoiceList = await invoices.ListAsync(resolvedTenant, cancellationToken).ConfigureAwait(false);
            var paidTotal = invoiceList.Where(i => i.Status == SubscriptionInvoiceStatus.Paid).Sum(i => i.TotalAmount);
            var issuedTotal = invoiceList.Where(i => i.Status == SubscriptionInvoiceStatus.Issued).Sum(i => i.TotalAmount);

            var orderList = await orders.ListForTenantAsync(resolvedTenant, cancellationToken).ConfigureAwait(false);
            var ordersById = orderList.ToDictionary(o => o.Id, StringComparer.Ordinal);

            var tenantPayments = (await payments.ListForTenantAsync(resolvedTenant, cancellationToken).ConfigureAwait(false)).ToList();

            var feeRate = TryParseFeeRate(zarinPal, out var feeRateValue) ? feeRateValue : (int?)null;

            var discrepancies = new List<object>();
            long gatewayTotal = 0;
            long expectedFees = 0;
            var gatewayPaidCount = 0;
            var gatewayCheckedCount = 0;
            var gatewayUnsupported = false;

            foreach (var payment in tenantPayments)
            {
                if (payment.Status is PaymentStatus.Verified or PaymentStatus.Refunded)
                {
                    gatewayTotal += payment.Amount;
                    gatewayPaidCount++;
                    if (feeRate is { } rate)
                    {
                        expectedFees += payment.Amount * rate / 10000;
                    }
                }
            }

            foreach (var payment in tenantPayments.Where(p => p.Status == PaymentStatus.Verified))
            {
                if (!ordersById.TryGetValue(payment.OrderId, out var order))
                {
                    discrepancies.Add(new { kind = "payment_without_order", paymentId = payment.Id, orderId = payment.OrderId, amount = payment.Amount });
                }
                else if (payment.Amount != order.TotalAmount)
                {
                    discrepancies.Add(new
                    {
                        kind = "amount_mismatch",
                        paymentId = payment.Id,
                        orderId = payment.OrderId,
                        paymentAmount = payment.Amount,
                        orderAmount = order.TotalAmount,
                    });
                }

                if (string.IsNullOrWhiteSpace(payment.Authority))
                {
                    continue;
                }

                gatewayCheckedCount++;
                GatewayStatusResult status;
                try
                {
                    status = await gateway.GetStatusAsync(payment.Authority, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch
                {
                    discrepancies.Add(new { kind = "gateway_unreachable", paymentId = payment.Id, orderId = payment.OrderId, amount = payment.Amount });
                    continue;
                }

                if (!status.Succeeded)
                {
                    if (string.Equals(status.ErrorCode, "GATEWAY_STATUS_UNSUPPORTED", StringComparison.Ordinal))
                    {
                        gatewayUnsupported = true;
                    }
                    else
                    {
                        discrepancies.Add(new
                        {
                            kind = "gateway_status_failed",
                            paymentId = payment.Id,
                            orderId = payment.OrderId,
                            amount = payment.Amount,
                            errorCode = status.ErrorCode,
                        });
                    }

                    continue;
                }

                if (!status.Paid)
                {
                    discrepancies.Add(new { kind = "gateway_not_paid", paymentId = payment.Id, orderId = payment.OrderId, amount = payment.Amount });
                }
            }

            foreach (var payment in tenantPayments.Where(p => p.Status == PaymentStatus.Redirected))
            {
                discrepancies.Add(new { kind = "unreconciled_payment", paymentId = payment.Id, orderId = payment.OrderId, amount = payment.Amount });
            }

            foreach (var invoice in invoiceList.Where(i => i.Status == SubscriptionInvoiceStatus.Issued && i.IsOverdue(DateTimeOffset.UtcNow)))
            {
                discrepancies.Add(new { kind = "overdue_invoice", invoiceId = invoice.Id, invoiceNo = invoice.Number, amount = invoice.TotalAmount, dueAt = invoice.DueAt });
            }

            var feeNote = feeRate is { } configuredRate
                ? $"Estimated gateway fee at {configuredRate / 100m}% of verified payments; confirm against the daily settlement file."
                : "Gateway fee rate is not configured (Payments:ZarinPal:FeeRateBps); fee totals are omitted until the rate is set.";

            return Results.Ok(new
            {
                tenantCode = resolvedTenant,
                reconciliation = new
                {
                    report.Scanned,
                    report.Verified,
                    report.StillPending,
                    report.Failed,
                },
                invoices = new
                {
                    paidTotal,
                    issuedTotal,
                    count = invoiceList.Count,
                },
                gateway = new
                {
                    verifiedTotal = gatewayTotal,
                    verifiedCount = gatewayPaidCount,
                    checkedCount = gatewayCheckedCount,
                    statusChecked = gatewayCheckedCount > 0 && !gatewayUnsupported,
                    feeRateBps = feeRate,
                    expectedFees = feeRate is null ? (long?)null : expectedFees,
                    note = feeNote,
                },
                discrepancies,
                discrepancyCount = discrepancies.Count,
            });
        });

        return app;
    }

    private static bool TryParseFeeRate(ZarinPalOptions options, out int feeRateBps)
    {
        feeRateBps = options.FeeRateBps;
        return feeRateBps is > 0 and <= 10000;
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

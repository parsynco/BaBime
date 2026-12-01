using Babimeh.Application.Billing;
using Babimeh.Web.Auth;
using Microsoft.AspNetCore.Mvc;

namespace Babimeh.Web.Api;

public static class RefundEndpoints
{
    public static IEndpointRouteBuilder MapRefundEndpoints(this IEndpointRouteBuilder app)
    {
        var customer = app.MapGroup("/api/v1/refunds")
            .RequireAuthorization("Customer");

        customer.MapPost("/request", async (
            [FromBody] RefundRequestDto request,
            IRefundRequestService service,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var tenantCode = request.TenantCode;
            var refund = await service.RequestRefundAsync(
                tenantCode,
                request.InvoiceId,
                request.Reason,
                Guid.Empty,
                cancellationToken).ConfigureAwait(false);

            return Results.Ok(new
            {
                id = refund.Id,
                status = refund.Status,
                invoiceId = refund.InvoiceId,
                amount = refund.Amount,
            });
        });

        var admin = app.MapGroup("/api/v1/admin/refunds")
            .RequireAuthorization(StaffPolicies.PlatformAdmin);

        admin.MapGet("/", async (
            string tenantCode,
            IRefundRequestStore store,
            CancellationToken cancellationToken) =>
        {
            var list = await store.ListForTenantAsync(tenantCode, cancellationToken).ConfigureAwait(false);
            return Results.Ok(list);
        });

        admin.MapPost("/{id:guid}/approve", async (
            Guid id,
            IRefundRequestService service,
            CancellationToken cancellationToken) =>
        {
            var refund = await service.ApproveAsync(id, Guid.Empty, cancellationToken).ConfigureAwait(false);
            return Results.Ok(new { id = refund.Id, status = refund.Status });
        });

        admin.MapPost("/{id:guid}/reject", async (
            Guid id,
            [FromBody] RejectRefundDto dto,
            IRefundRequestService service,
            CancellationToken cancellationToken) =>
        {
            var refund = await service.RejectAsync(id, dto.Reason, Guid.Empty, cancellationToken).ConfigureAwait(false);
            return Results.Ok(new { id = refund.Id, status = refund.Status });
        });

        // Corrective invoice endpoint
        admin.MapPost("/corrective-invoice", async (
            [FromBody] CorrectiveInvoiceDto dto,
            IInvoiceService invoices,
            CancellationToken cancellationToken) =>
        {
            var result = await invoices.IssueCorrectiveAsync(
                dto.TenantCode,
                dto.OriginalInvoiceId,
                dto.Reason,
                "platform",
                null,
                cancellationToken).ConfigureAwait(false);

            if (!result.Succeeded)
            {
                return Results.BadRequest(new { error = new { code = result.ErrorCode, message = result.ErrorMessage } });
            }

            return Results.Ok(new
            {
                id = result.Invoice!.Id,
                invoiceNo = result.Invoice.InvoiceNo,
                totalAmount = result.Invoice.TotalAmount,
            });
        });

        return app;
    }
}

public sealed record RefundRequestDto(string TenantCode, Guid InvoiceId, string Reason);
public sealed record RejectRefundDto(string Reason);
public sealed record CorrectiveInvoiceDto(string TenantCode, Guid OriginalInvoiceId, string Reason);

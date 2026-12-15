using System.Security.Claims;
using InsuHub.Application.Auditing;
using InsuHub.Application.Billing;
using InsuHub.Application.Common;
using InsuHub.Domain.Identity;
using InsuHub.Infrastructure.Identity;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Mvc;

namespace InsuHub.Web.Api;

public static class RefundEndpoints
{
    public static IEndpointRouteBuilder MapRefundEndpoints(this IEndpointRouteBuilder app)
    {
        var customer = app.MapGroup("/api/v1/refunds")
            .RequireAuthorization("Customer");

        customer.MapPost("/request", async (
            [FromBody] RefundRequestDto request,
            IRefundRequestService service,
            ClaimsPrincipal user,
            CancellationToken cancellationToken) =>
        {
            if (!TryReadCustomer(user, out var tenantCode, out var customerId))
            {
                return Results.Unauthorized();
            }

            if (request.InvoiceId == Guid.Empty || string.IsNullOrWhiteSpace(request.Reason))
            {
                return Results.Json(
                    new { error = new { code = "REFUND_INPUT_INVALID", message = "شناسه فاکتور و دلیل الزامی است." } },
                    statusCode: StatusCodes.Status400BadRequest);
            }

            try
            {
                var refund = await service.RequestRefundAsync(
                    tenantCode,
                    request.InvoiceId,
                    request.Reason.Trim(),
                    customerId,
                    cancellationToken).ConfigureAwait(false);

                return Results.Ok(new
                {
                    id = refund.Id,
                    status = refund.Status,
                    invoiceId = refund.InvoiceId,
                    amount = refund.Amount,
                });
            }
            catch (ArgumentException ex)
            {
                return Results.Json(
                    new { error = new { code = "REFUND_NOT_ALLOWED", message = ex.Message } },
                    statusCode: StatusCodes.Status400BadRequest);
            }
        });

        var admin = app.MapGroup("/api/v1/admin/refunds")
            .RequireAuthorization(StaffPolicies.PlatformAdmin);

        admin.MapGet("/", async (
            string? tenantCode,
            ITenantContext tenantContext,
            IRefundRequestStore store,
            CancellationToken cancellationToken) =>
        {
            var resolvedTenant = ResolveTenantCode(tenantCode, tenantContext);
            if (resolvedTenant is null)
            {
                return Results.Forbid();
            }

            var list = await store.ListForTenantAsync(resolvedTenant, cancellationToken).ConfigureAwait(false);
            return Results.Ok(list);
        });

        admin.MapPost("/{id:guid}/approve", async (
            Guid id,
            ClaimsPrincipal user,
            IRefundRequestService service,
            CancellationToken cancellationToken) =>
        {
            var actorId = ReadStaffActorId(user);
            try
            {
                var refund = await service.ApproveAsync(id, actorId, cancellationToken).ConfigureAwait(false);
                return Results.Ok(new { id = refund.Id, status = refund.Status, invoiceId = refund.InvoiceId, amount = refund.Amount });
            }
            catch (InvalidOperationException ex) when (ex.Message.Contains("not found", StringComparison.OrdinalIgnoreCase))
            {
                return Results.NotFound(new { error = new { code = "REFUND_NOT_FOUND", message = "درخواست یافت نشد." } });
            }
            catch (InvalidOperationException ex)
            {
                return Results.Json(
                    new { error = new { code = "REFUND_STATE_INVALID", message = ex.Message } },
                    statusCode: StatusCodes.Status409Conflict);
            }
        });

        admin.MapPost("/{id:guid}/reject", async (
            Guid id,
            [FromBody] RejectRefundDto dto,
            ClaimsPrincipal user,
            IRefundRequestService service,
            CancellationToken cancellationToken) =>
        {
            if (dto is null || string.IsNullOrWhiteSpace(dto.Reason))
            {
                return Results.Json(
                    new { error = new { code = "REFUND_INPUT_INVALID", message = "دلیل رد الزامی است." } },
                    statusCode: StatusCodes.Status400BadRequest);
            }

            var actorId = ReadStaffActorId(user);
            try
            {
                var refund = await service.RejectAsync(id, dto.Reason.Trim(), actorId, cancellationToken).ConfigureAwait(false);
                return Results.Ok(new { id = refund.Id, status = refund.Status });
            }
            catch (InvalidOperationException ex) when (ex.Message.Contains("not found", StringComparison.OrdinalIgnoreCase))
            {
                return Results.NotFound(new { error = new { code = "REFUND_NOT_FOUND", message = "درخواست یافت نشد." } });
            }
            catch (InvalidOperationException ex)
            {
                return Results.Json(
                    new { error = new { code = "REFUND_STATE_INVALID", message = ex.Message } },
                    statusCode: StatusCodes.Status409Conflict);
            }
        });

        admin.MapPost("/corrective-invoice", async (
            [FromBody] CorrectiveInvoiceDto dto,
            ClaimsPrincipal user,
            ITenantContext tenantContext,
            IInvoiceService invoices,
            IRefundRequestStore refundStore,
            IAuditLog audit,
            CancellationToken cancellationToken) =>
        {
            if (dto is null || dto.OriginalInvoiceId == Guid.Empty || string.IsNullOrWhiteSpace(dto.Reason))
            {
                return Results.Json(
                    new { error = new { code = "REFUND_INPUT_INVALID", message = "شناسه فاکتور و دلیل الزامی است." } },
                    statusCode: StatusCodes.Status400BadRequest);
            }

            var tenantCode = ResolveTenantCode(dto.TenantCode, tenantContext);
            if (tenantCode is null)
            {
                return Results.Forbid();
            }

            var existingRefund = await refundStore.FindByInvoiceAsync(tenantCode, dto.OriginalInvoiceId, cancellationToken).ConfigureAwait(false);
            if (existingRefund is null)
            {
                return Results.NotFound(new { error = new { code = "REFUND_REQUEST_NOT_FOUND", message = "برای این فاکتور درخواست بازپرداختی یافت نشد." } });
            }

            var actorEmail = user.FindFirstValue(ClaimTypes.Email) ?? user.Identity?.Name ?? "platform";
            var actorId = ReadStaffActorId(user);
            var result = await invoices.IssueCorrectiveAsync(
                tenantCode,
                dto.OriginalInvoiceId,
                dto.Reason.Trim(),
                actorEmail,
                actorId == Guid.Empty ? null : actorId,
                cancellationToken).ConfigureAwait(false);

            if (!result.Succeeded)
            {
                return Results.BadRequest(new { error = new { code = result.ErrorCode, message = result.ErrorMessage } });
            }

            await refundStore.SetCorrectiveInvoiceAsync(existingRefund.Id, result.Invoice!.Id, cancellationToken).ConfigureAwait(false);

            await audit.RecordAsync(
                new AuditEntry(
                    "billing.corrective_invoice_requested",
                    $"صدور صورتحساب اصلاحی برای فاکتور {dto.OriginalInvoiceId} توسط {actorEmail} درخواست شد.",
                    TenantCode: tenantCode,
                    ActorId: actorId == Guid.Empty ? null : actorId,
                    ActorEmail: actorEmail,
                    EntityType: "subscription_invoice",
                    EntityId: result.Invoice!.Id.ToString()),
                cancellationToken).ConfigureAwait(false);

            return Results.Ok(new
            {
                id = result.Invoice!.Id,
                invoiceNo = result.Invoice.InvoiceNo,
                totalAmount = result.Invoice.TotalAmount,
                refundRequestId = existingRefund.Id,
            });
        });

        return app;
    }

    private static bool TryReadCustomer(ClaimsPrincipal user, out string tenantCode, out Guid customerId)
    {
        tenantCode = user.FindFirstValue(CustomerJwtIssuer.TenantCodeClaim) ?? string.Empty;
        var idValue = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub");
        customerId = Guid.Empty;
        return !string.IsNullOrWhiteSpace(tenantCode) && Guid.TryParse(idValue, out customerId) && customerId != Guid.Empty;
    }

    private static Guid ReadStaffActorId(ClaimsPrincipal user)
    {
        var raw = user.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(raw, out var id) ? id : Guid.Empty;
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

public sealed record RefundRequestDto(Guid InvoiceId, string Reason);
public sealed record RejectRefundDto(string Reason);
public sealed record CorrectiveInvoiceDto(string TenantCode, Guid OriginalInvoiceId, string Reason);

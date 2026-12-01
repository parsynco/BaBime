using System.Security.Claims;
using Babimeh.Application.Common;
using Babimeh.Application.DiscountTransfers;
using Babimeh.Web.Auth;

namespace Babimeh.Web.Api;

/// <summary>
/// API (S9). tenant_admin tenant
/// expectedVersion snapshot.
/// </summary>
public static class DiscountTransferReviewEndpoints
{
    public sealed record DiscountReviewActionRequest(
        int ExpectedVersion,
        string? Note = null,
        string? ReasonCode = null);

    public static IEndpointRouteBuilder MapDiscountTransferReviewEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var group = app.MapGroup("/api/v1/expert/discount-transfers")
            .RequireAuthorization(StaffPolicies.Expert);

        group.MapGet(string.Empty, async (
            string? status,
            string? search,
            int? take,
            ITenantContext tenant,
            IDiscountTransferReviewService service,
            CancellationToken ct) =>
        {
            if (tenant.TenantCode is not { } tenantCode)
            {
                return TenantRequired();
            }

            var view = await service.ListAsync(
                tenantCode,
                new DiscountReviewQuery(status, search, take ?? 50),
                ct);

            return Results.Ok(new
            {
                data = view.Items,
                summary = view.Summary,
                reasonCodes = DiscountReviewReasonCodes.All,
            });
        });

        group.MapGet("/{requestId:guid}", async (
            Guid requestId,
            ITenantContext tenant,
            IDiscountTransferReviewService service,
            CancellationToken ct) =>
        {
            if (tenant.TenantCode is not { } tenantCode)
            {
                return TenantRequired();
            }

            var detail = await service.GetAsync(tenantCode, requestId, ct);
            return detail is null
                ? NotFound("DISCOUNT_TRANSFER_NOT_FOUND", "درخواست انتقال تخفیف یافت نشد.")
                : Results.Ok(new { data = detail });
        });

        group.MapPost("/{requestId:guid}/approve", async (
            Guid requestId,
            DiscountReviewActionRequest? body,
            ClaimsPrincipal user,
            ITenantContext tenant,
            IDiscountTransferReviewService service,
            CancellationToken ct) =>
        {
            if (tenant.TenantCode is not { } tenantCode)
            {
                return TenantRequired();
            }

            if (BuildContext(tenantCode, requestId, body, user) is not { } context)
            {
                return BadRequest("ACTION_BODY_INVALID", "بدنه درخواست معتبر نیست.");
            }

            return ToResult(await service.ApproveAsync(context, body!.Note, ct));
        });

        group.MapPost("/{requestId:guid}/reject", async (
            Guid requestId,
            DiscountReviewActionRequest? body,
            ClaimsPrincipal user,
            ITenantContext tenant,
            IDiscountTransferReviewService service,
            CancellationToken ct) =>
        {
            if (tenant.TenantCode is not { } tenantCode)
            {
                return TenantRequired();
            }

            if (BuildContext(tenantCode, requestId, body, user) is not { } context)
            {
                return BadRequest("ACTION_BODY_INVALID", "بدنه درخواست معتبر نیست.");
            }

            return ToResult(await service.RejectAsync(context, body!.ReasonCode ?? string.Empty, body.Note, ct));
        });

        group.MapPost("/{requestId:guid}/request-documents", async (
            Guid requestId,
            DiscountReviewActionRequest? body,
            ClaimsPrincipal user,
            ITenantContext tenant,
            IDiscountTransferReviewService service,
            CancellationToken ct) =>
        {
            if (tenant.TenantCode is not { } tenantCode)
            {
                return TenantRequired();
            }

            if (BuildContext(tenantCode, requestId, body, user) is not { } context)
            {
                return BadRequest("ACTION_BODY_INVALID", "بدنه درخواست معتبر نیست.");
            }

            return ToResult(await service.RequestDocumentsAsync(
                context, body!.ReasonCode ?? string.Empty, body.Note, ct));
        });

        group.MapGet("/{requestId:guid}/documents/{documentId:guid}", async (
            Guid requestId,
            Guid documentId,
            ITenantContext tenant,
            IDiscountTransferDocumentService documents,
            CancellationToken ct) =>
        {
            if (tenant.TenantCode is not { } tenantCode)
            {
                return TenantRequired();
            }

            var result = await documents.OpenAsync(tenantCode, null, requestId, documentId, ct);
            return result.Succeeded
                ? Results.File(
                    result.Content!.Content,
                    result.Content.ContentType,
                    result.Content.FileName)
                : NotFound("DOCUMENT_NOT_FOUND", "مدرک یافت نشد.");
        });

        return app;
    }

    private static DiscountReviewActionContext? BuildContext(
        string tenantCode,
        Guid requestId,
        DiscountReviewActionRequest? body,
        ClaimsPrincipal user)
    {
        if (body is null || body.ExpectedVersion <= 0)
        {
            return null;
        }

        var idValue = user.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(idValue, out var staffUserId))
        {
            return null;
        }

        var name = user.FindFirstValue(StaffClaims.DisplayName)
            ?? user.FindFirstValue(ClaimTypes.Email)
            ?? "کارشناس";

        return new DiscountReviewActionContext(tenantCode, requestId, body.ExpectedVersion, staffUserId, name);
    }

    private static IResult ToResult(DiscountReviewActionResult result) =>
        result.Succeeded
            ? Results.Ok(new
            {
                data = new
                {
                    version = result.Version,
                    status = result.Status?.ToString().ToLowerInvariant(),
                },
            })
            : result.ErrorCode switch
            {
                "DISCOUNT_TRANSFER_NOT_FOUND" => NotFound(result.ErrorCode, result.ErrorMessage!),
                "REASON_CODE_INVALID" => BadRequest(result.ErrorCode, result.ErrorMessage!),
                "DOCUMENTS_INCOMPLETE" or "RULES_FAILED" or "RELATIONSHIP_UNVERIFIED" =>
                    Results.Json(
                        new { error = new { code = result.ErrorCode, message = result.ErrorMessage } },
                        statusCode: StatusCodes.Status422UnprocessableEntity),
                _ => Conflict(result.ErrorCode ?? "DISCOUNT_REVIEW_FAILED", result.ErrorMessage ?? "اقدام انجام نشد."),
            };

    private static IResult TenantRequired() => Results.Json(
        new { error = new { code = "TENANT_REQUIRED", message = "این نشست به هیچ شرکتی متصل نیست." } },
        statusCode: StatusCodes.Status403Forbidden);

    private static IResult NotFound(string code, string message) => Results.Json(
        new { error = new { code, message } },
        statusCode: StatusCodes.Status404NotFound);

    private static IResult BadRequest(string code, string message) => Results.Json(
        new { error = new { code, message } },
        statusCode: StatusCodes.Status400BadRequest);

    private static IResult Conflict(string code, string message) => Results.Json(
        new { error = new { code, message } },
        statusCode: StatusCodes.Status409Conflict);
}

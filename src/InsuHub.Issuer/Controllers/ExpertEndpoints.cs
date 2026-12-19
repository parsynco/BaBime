using System.Security.Claims;
using InsuHub.Application.Common;
using InsuHub.Application.Experts;
using InsuHub.Web.Auth;

namespace InsuHub.Web.Api;

/// <summary>
/// API S7. tenant_admin (platform_admin tenant)
/// tenant_code expectedVersion.
/// </summary>
public static class ExpertEndpoints
{
    public sealed record ExpertActionRequest(
        int ExpectedVersion,
        string? Note = null,
        string? PolicyNumber = null,
        string? TrackingCode = null,
        string? ReasonCode = null);

    public static IEndpointRouteBuilder MapExpertEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var staff = app.MapGroup("/api/v1/expert")
            .RequireAuthorization(StaffPolicies.Expert);

        staff.MapGet("/queue", async (
            string? status,
            string? search,
            int? take,
            ClaimsPrincipal user,
            ITenantContext tenant,
            IExpertQueueService queue,
            CancellationToken ct) =>
        {
            if (tenant.TenantCode is not { } tenantCode)
            {
                return TenantRequired();
            }

            var view = await queue.ListAsync(
                tenantCode,
                new ExpertQueueQuery(status, search, take ?? 50),
                ct);

            return Results.Ok(new
            {
                data = view.Items,
                summary = view.Summary,
                reasonCodes = ExpertReasonCodes.All,
                serverTime = DateTimeOffset.UtcNow,
            });
        });

        staff.MapGet("/cases/{orderId}", async (
            string orderId,
            ITenantContext tenant,
            IExpertQueueService queue,
            CancellationToken ct) =>
        {
            if (tenant.TenantCode is not { } tenantCode)
            {
                return TenantRequired();
            }

            var detail = await queue.GetAsync(tenantCode, orderId, ct);
            return detail is null ? NotFound("ORDER_NOT_FOUND", "پرونده یافت نشد.") : Results.Ok(new { data = detail });
        });

        staff.MapPost("/cases/{orderId}/assign", async (
            string orderId,
            ExpertActionRequest? body,
            ClaimsPrincipal user,
            ITenantContext tenant,
            IExpertQueueService queue,
            CancellationToken ct) =>
        {
            if (tenant.TenantCode is not { } tenantCode)
            {
                return TenantRequired();
            }

            if (BuildContext(tenantCode, orderId, body, user) is not { } context)
            {
                return BadRequest("ACTION_BODY_INVALID", "بدنه درخواست معتبر نیست.");
            }

            return ToResult(await queue.AssignAsync(context, ct));
        });

        staff.MapPost("/cases/{orderId}/approve", async (
            string orderId,
            ExpertActionRequest? body,
            ClaimsPrincipal user,
            ITenantContext tenant,
            IExpertQueueService queue,
            CancellationToken ct) =>
        {
            if (tenant.TenantCode is not { } tenantCode)
            {
                return TenantRequired();
            }

            if (BuildContext(tenantCode, orderId, body, user) is not { } context)
            {
                return BadRequest("ACTION_BODY_INVALID", "بدنه درخواست معتبر نیست.");
            }

            return ToResult(await queue.ApproveAsync(
                context, body!.PolicyNumber, body.TrackingCode, body.Note, ct));
        });

        staff.MapPost("/cases/{orderId}/reject", async (
            string orderId,
            ExpertActionRequest? body,
            ClaimsPrincipal user,
            ITenantContext tenant,
            IExpertQueueService queue,
            CancellationToken ct) =>
        {
            if (tenant.TenantCode is not { } tenantCode)
            {
                return TenantRequired();
            }

            if (BuildContext(tenantCode, orderId, body, user) is not { } context)
            {
                return BadRequest("ACTION_BODY_INVALID", "بدنه درخواست معتبر نیست.");
            }

            return ToResult(await queue.RejectAsync(context, body!.ReasonCode ?? string.Empty, body.Note, ct));
        });

        staff.MapPost("/cases/{orderId}/escalate", async (
            string orderId,
            ExpertActionRequest? body,
            ClaimsPrincipal user,
            ITenantContext tenant,
            IExpertQueueService queue,
            CancellationToken ct) =>
        {
            if (tenant.TenantCode is not { } tenantCode)
            {
                return TenantRequired();
            }

            if (BuildContext(tenantCode, orderId, body, user) is not { } context)
            {
                return BadRequest("ACTION_BODY_INVALID", "بدنه درخواست معتبر نیست.");
            }

            return ToResult(await queue.EscalateAsync(context, body!.Note, ct));
        });

        staff.MapPost("/cases/{orderId}/documents", async (
            string orderId,
            ExpertActionRequest? body,
            ClaimsPrincipal user,
            ITenantContext tenant,
            IExpertQueueService queue,
            CancellationToken ct) =>
        {
            if (tenant.TenantCode is not { } tenantCode)
            {
                return TenantRequired();
            }

            if (BuildContext(tenantCode, orderId, body, user) is not { } context)
            {
                return BadRequest("ACTION_BODY_INVALID", "بدنه درخواست معتبر نیست.");
            }

            return ToResult(await queue.RequestDocumentsAsync(
                context, body!.ReasonCode ?? string.Empty, body.Note, ct));
        });

        staff.MapPost("/cases/{orderId}/notes", async (
            string orderId,
            ExpertActionRequest? body,
            ClaimsPrincipal user,
            ITenantContext tenant,
            IExpertQueueService queue,
            CancellationToken ct) =>
        {
            if (tenant.TenantCode is not { } tenantCode)
            {
                return TenantRequired();
            }

            if (BuildContext(tenantCode, orderId, body, user) is not { } context)
            {
                return BadRequest("ACTION_BODY_INVALID", "بدنه درخواست معتبر نیست.");
            }

            return ToResult(await queue.AddNoteAsync(context, body!.Note ?? string.Empty, ct));
        });

        staff.MapPost("/cases/{orderId}/return-to-support", async (
            string orderId,
            ExpertActionRequest? body,
            ClaimsPrincipal user,
            ITenantContext tenant,
            IExpertQueueService queue,
            CancellationToken ct) =>
        {
            if (tenant.TenantCode is not { } tenantCode)
            {
                return TenantRequired();
            }

            if (BuildContext(tenantCode, orderId, body, user) is not { } context)
            {
                return BadRequest("ACTION_BODY_INVALID", "بدنه درخواست معتبر نیست.");
            }

            return ToResult(await queue.ReturnToSupportAsync(context, body!.ReasonCode ?? string.Empty, body.Note, ct));
        });

        staff.MapPost("/cases/{orderId}/return-to-seller", async (
            string orderId,
            ExpertActionRequest? body,
            ClaimsPrincipal user,
            ITenantContext tenant,
            IExpertQueueService queue,
            CancellationToken ct) =>
        {
            if (tenant.TenantCode is not { } tenantCode)
            {
                return TenantRequired();
            }

            if (BuildContext(tenantCode, orderId, body, user) is not { } context)
            {
                return BadRequest("ACTION_BODY_INVALID", "بدنه درخواست معتبر نیست.");
            }

            return ToResult(await queue.ReturnToSellerAsync(context, body!.ReasonCode ?? string.Empty, body.Note, ct));
        });

        staff.MapPost("/cases/{orderId}/resolve-return", async (
            string orderId,
            ExpertActionRequest? body,
            ClaimsPrincipal user,
            ITenantContext tenant,
            IExpertQueueService queue,
            CancellationToken ct) =>
        {
            if (tenant.TenantCode is not { } tenantCode)
            {
                return TenantRequired();
            }

            if (BuildContext(tenantCode, orderId, body, user) is not { } context)
            {
                return BadRequest("ACTION_BODY_INVALID", "بدنه درخواست معتبر نیست.");
            }

            return ToResult(await queue.ResolveReturnAsync(context, body!.Note, ct));
        });

        staff.MapPost("/cases/{orderId}/forward-to-seller", async (
            string orderId,
            ExpertActionRequest? body,
            ClaimsPrincipal user,
            ITenantContext tenant,
            IExpertQueueService queue,
            CancellationToken ct) =>
        {
            if (tenant.TenantCode is not { } tenantCode)
            {
                return TenantRequired();
            }

            if (BuildContext(tenantCode, orderId, body, user) is not { } context)
            {
                return BadRequest("ACTION_BODY_INVALID", "بدنه درخواست معتبر نیست.");
            }

            return ToResult(await queue.ForwardToSellerAsync(context, body!.ReasonCode ?? string.Empty, body.Note, ct));
        });

        staff.MapPost("/cases/{orderId}/forward-to-support", async (
            string orderId,
            ExpertActionRequest? body,
            ClaimsPrincipal user,
            ITenantContext tenant,
            IExpertQueueService queue,
            CancellationToken ct) =>
        {
            if (tenant.TenantCode is not { } tenantCode)
            {
                return TenantRequired();
            }

            if (BuildContext(tenantCode, orderId, body, user) is not { } context)
            {
                return BadRequest("ACTION_BODY_INVALID", "بدنه درخواست معتبر نیست.");
            }

            return ToResult(await queue.ForwardToSupportAsync(context, body!.ReasonCode ?? string.Empty, body.Note, ct));
        });

        return app;
    }

    private static ExpertActionContext? BuildContext(
        string tenantCode,
        string orderId,
        ExpertActionRequest? body,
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

        return new ExpertActionContext(tenantCode, orderId, body.ExpectedVersion, staffUserId, name);
    }

    private static IResult ToResult(ExpertActionResult result) =>
        result.Succeeded
            ? Results.Ok(new
            {
                data = new
                {
                    policyNumber = result.PolicyNumber,
                    version = result.Version,
                },
            })
            : result.ErrorCode switch
            {
                "ORDER_NOT_FOUND" => NotFound(result.ErrorCode, result.ErrorMessage!),
                "REASON_CODE_INVALID" => BadRequest(result.ErrorCode, result.ErrorMessage!),
                _ => Conflict(result.ErrorCode ?? "EXPERT_ACTION_FAILED", result.ErrorMessage ?? "اقدام انجام نشد."),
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

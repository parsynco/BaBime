using System.Security.Claims;
using InsuHub.Application.Common;
using InsuHub.Application.Orders;
using InsuHub.Web.Api;
using InsuHub.Web.Auth;

namespace InsuHub.TenantPanel.Controllers;

public static class OrderCommentEndpoints
{
    public sealed record AddNoteRequest(string Body);
    public sealed record AddCallLogRequest(string Body);
    public sealed record UploadDocumentRequest(string FileUrl);

    public static IEndpointRouteBuilder MapOrderCommentEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var comments = app.MapGroup("/api/v1/orders/{orderId}/comments").RequireAuthorization(StaffPolicies.TenantPanel);
        comments.MapGet("/", async (string orderId, ClaimsPrincipal user, ITenantContext tenant, IOrderCommentService svc, CancellationToken ct) =>
        {
            if (tenant.TenantCode is not { } code) return TenantRequired();
            var role = user.FindFirstValue(ClaimTypes.Role);
            var items = await svc.ListAsync(code, orderId, role, ct);
            return Results.Ok(new { data = items });
        });
        comments.MapPost("/notes", async (string orderId, AddNoteRequest body, ClaimsPrincipal user, ITenantContext tenant, IOrderCommentService svc, CancellationToken ct) =>
        {
            if (tenant.TenantCode is not { } code) return TenantRequired();
            var userId = GetUserId(user);
            var role = user.FindFirstValue(ClaimTypes.Role);
            try
            {
                var c = await svc.AddNoteAsync(code, orderId, userId, role, body.Body, ct);
                return Results.Ok(new { data = c });
            }
            catch (InvalidOperationException ex)
            {
                return Results.BadRequest(new { error = new { code = "FORBIDDEN", message = ex.Message } });
            }
        });
        comments.MapPost("/call-logs", async (string orderId, AddCallLogRequest body, ClaimsPrincipal user, ITenantContext tenant, IOrderCommentService svc, CancellationToken ct) =>
        {
            if (tenant.TenantCode is not { } code) return TenantRequired();
            var userId = GetUserId(user);
            var role = user.FindFirstValue(ClaimTypes.Role);
            try
            {
                var c = await svc.AddCallLogAsync(code, orderId, userId, role, body.Body, ct);
                return Results.Ok(new { data = c });
            }
            catch (InvalidOperationException ex)
            {
                return Results.BadRequest(new { error = new { code = "FORBIDDEN", message = ex.Message } });
            }
        });

        var docs = app.MapGroup("/api/v1/orders/{orderId}/documents").RequireAuthorization(StaffPolicies.TenantPanel);
        docs.MapGet("/", async (string orderId, ClaimsPrincipal user, ITenantContext tenant, IOrderDocumentService svc, CancellationToken ct) =>
        {
            if (tenant.TenantCode is not { } code) return TenantRequired();
            var role = user.FindFirstValue(ClaimTypes.Role);
            // accountant can view documents; no hiding needed (accountant allowed)
            var items = await svc.ListAsync(code, orderId, ct);
            return Results.Ok(new { data = items });
        });
        docs.MapPost("/", async (string orderId, UploadDocumentRequest body, ClaimsPrincipal user, ITenantContext tenant, IOrderDocumentService svc, CancellationToken ct) =>
        {
            if (tenant.TenantCode is not { } code) return TenantRequired();
            var userId = GetUserId(user);
            var role = user.FindFirstValue(ClaimTypes.Role);
            try
            {
                var d = await svc.AddAsync(code, orderId, userId, role, body.FileUrl, ct);
                return Results.Ok(new { data = d });
            }
            catch (InvalidOperationException ex)
            {
                return Results.BadRequest(new { error = new { code = "FORBIDDEN", message = ex.Message } });
            }
        });

        return app;
    }

    private static Guid GetUserId(ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var g) ? g : Guid.Empty;

    private static IResult TenantRequired() =>
        Results.Json(new { error = new { code = "TENANT_REQUIRED", message = "کد مستأجر یافت نشد." } },
            statusCode: StatusCodes.Status400BadRequest);
}

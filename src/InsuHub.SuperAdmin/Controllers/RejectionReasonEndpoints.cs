using System.Security.Claims;
using InsuHub.Application.Experts;
using InsuHub.Web.Auth;

namespace InsuHub.Web.Api;

public static class RejectionReasonEndpoints
{
    public sealed record RejectionReasonRequest(string Code, string Title, string? Description, bool Active = true, bool AllowFreeText = false);

    public static IEndpointRouteBuilder MapRejectionReasonEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var admin = app.MapGroup("/api/v1/admin/rejection-reasons")
            .RequireAuthorization(StaffPolicies.PlatformAdmin);

        admin.MapGet("/", async (IRejectionReasonStore store, bool? includeInactive, CancellationToken ct) =>
        {
            var items = await store.ListAsync(includeInactive ?? false, ct);
            return Results.Ok(new { data = items });
        });

        admin.MapGet("/{code}", async (string code, IRejectionReasonStore store, CancellationToken ct) =>
        {
            var item = await store.FindByCodeAsync(code, ct);
            return item is null
                ? Results.Json(new { error = new { code = "REJECTION_REASON_NOT_FOUND", message = "دلیل رد یافت نشد." } }, statusCode: StatusCodes.Status404NotFound)
                : Results.Ok(new { data = item });
        });

        admin.MapPost("/", async (RejectionReasonRequest? body, IRejectionReasonStore store, TimeProvider time, CancellationToken ct) =>
        {
            if (body is null || string.IsNullOrWhiteSpace(body.Code) || string.IsNullOrWhiteSpace(body.Title))
            {
                return Results.Json(new { error = new { code = "REJECTION_REASON_INVALID", message = "کد و عنوان الزامی است." } }, statusCode: StatusCodes.Status400BadRequest);
            }

            var now = time.GetUtcNow();
            var reason = new RejectionReason(
                Guid.NewGuid(),
                "platform",
                body.Code.Trim().ToUpperInvariant(),
                body.Title.Trim(),
                body.Description?.Trim(),
                body.Active,
                body.AllowFreeText,
                now,
                now);
            await store.UpsertAsync(reason, ct);
            return Results.Created($"/api/v1/admin/rejection-reasons/{reason.Code}", new { data = reason });
        });

        admin.MapPut("/{code}", async (string code, RejectionReasonRequest? body, IRejectionReasonStore store, TimeProvider time, CancellationToken ct) =>
        {
            if (body is null || string.IsNullOrWhiteSpace(body.Title))
            {
                return Results.Json(new { error = new { code = "REJECTION_REASON_INVALID", message = "عنوان الزامی است." } }, statusCode: StatusCodes.Status400BadRequest);
            }

            var existing = await store.FindByCodeAsync(code, ct);
            var now = time.GetUtcNow();
            var reason = new RejectionReason(
                existing?.Id ?? Guid.NewGuid(),
                existing?.TenantCode ?? "platform",
                string.IsNullOrWhiteSpace(body.Code) ? code : body.Code.Trim().ToUpperInvariant(),
                body.Title.Trim(),
                body.Description?.Trim(),
                body.Active,
                body.AllowFreeText,
                existing?.CreatedAt ?? now,
                now);
            await store.UpsertAsync(reason, ct);
            return Results.Ok(new { data = reason });
        });

        return app;
    }
}

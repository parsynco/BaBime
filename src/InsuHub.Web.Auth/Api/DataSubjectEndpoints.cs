using System.Security.Claims;
using InsuHub.Application.Consent;
using InsuHub.Infrastructure.Identity;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Mvc;

namespace InsuHub.Web.Api;

public static class DataSubjectEndpoints
{
    public static IEndpointRouteBuilder MapDataSubjectEndpoints(this IEndpointRouteBuilder app)
    {
        var customer = app.MapGroup("/api/v1/me/data-requests")
            .RequireAuthorization("Customer");

        customer.MapPost("/access", async (
            ClaimsPrincipal user,
            IDataSubjectRequestService service,
            CancellationToken ct) =>
        {
            if (!TryReadCaller(user, out var tenantCode, out var customerId))
                return Unauthorized();
            var r = await service.RequestAccessAsync(tenantCode, customerId, null, ct);
            return Results.Ok(new { data = ToDto(r) });
        });

        customer.MapPost("/deletion", async (
            ClaimsPrincipal user,
            IDataSubjectRequestService service,
            CancellationToken ct) =>
        {
            if (!TryReadCaller(user, out var tenantCode, out var customerId))
                return Unauthorized();
            var r = await service.RequestDeletionAsync(tenantCode, customerId, null, ct);
            return Results.Ok(new { data = ToDto(r) });
        });

        customer.MapGet("/", async (
            ClaimsPrincipal user,
            IDataSubjectRequestService service,
            CancellationToken ct) =>
        {
            if (!TryReadCaller(user, out var tenantCode, out var customerId))
                return Unauthorized();
            var items = await service.ListForCustomerAsync(tenantCode, customerId, ct);
            return Results.Ok(new { data = items.Select(ToDto) });
        });

        var admin = app.MapGroup("/api/v1/admin/data-subject-requests")
            .RequireAuthorization(StaffPolicies.PlatformAdmin);

        admin.MapGet("/", async (
            string tenantCode,
            IDataSubjectRequestService service,
            CancellationToken ct) =>
        {
            var items = await service.ListForTenantAsync(tenantCode, ct);
            return Results.Ok(new { data = items.Select(ToDto) });
        });

        admin.MapPost("/{id:guid}/approve", async (
            Guid id,
            IDataSubjectRequestService service,
            ClaimsPrincipal user,
            CancellationToken ct) =>
        {
            var adminId = GetActorId(user);
            var r = await service.ProcessAsync(id, "approve", adminId, null, ct);
            if (r is null) return Results.NotFound();
            return Results.Ok(new { data = ToDto(r) });
        });

        admin.MapPost("/{id:guid}/reject", async (
            Guid id,
            [FromBody] RejectDataSubjectDto dto,
            IDataSubjectRequestService service,
            ClaimsPrincipal user,
            CancellationToken ct) =>
        {
            var adminId = GetActorId(user);
            var r = await service.ProcessAsync(id, "reject", adminId, dto.Reason, ct);
            if (r is null) return Results.NotFound();
            return Results.Ok(new { data = ToDto(r) });
        });

        return app;
    }

    private static bool TryReadCaller(ClaimsPrincipal user, out string tenantCode, out Guid customerId)
    {
        tenantCode = user.FindFirstValue(CustomerJwtIssuer.TenantCodeClaim) ?? string.Empty;
        var idValue = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub");
        customerId = Guid.Empty;
        return !string.IsNullOrWhiteSpace(tenantCode) && Guid.TryParse(idValue, out customerId);
    }

    private static Guid GetActorId(ClaimsPrincipal user)
    {
        var v = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub");
        return Guid.TryParse(v, out var g) ? g : Guid.Empty;
    }

    private static object ToDto(DataSubjectRequest r) => new
    {
        id = r.Id,
        tenantCode = r.TenantCode,
        customerId = r.CustomerId,
        kind = r.Kind,
        status = r.Status,
        reason = r.Reason,
        reviewNote = r.ReviewNote,
        createdAt = r.CreatedAt,
        processedAt = r.ProcessedAt,
        processedBy = r.ProcessedBy,
    };

    private static IResult Unauthorized() => Results.Json(
        new { error = new { code = "UNAUTHORIZED", message = "دسترسی نیازمند ورود است." } },
        statusCode: StatusCodes.Status401Unauthorized);

    public sealed record RejectDataSubjectDto(string? Reason);
}

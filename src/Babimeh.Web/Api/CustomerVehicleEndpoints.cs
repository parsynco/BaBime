using System.Security.Claims;
using Babimeh.Application.Customers;
using Babimeh.Infrastructure.Identity;

namespace Babimeh.Web.Api;

public static class CustomerVehicleEndpoints
{
    public sealed record SavedVehicleRequest(string Plate, string? Nickname, string? OwnerNationalId, int? BirthYear, string? Mobile);

    public static IEndpointRouteBuilder MapCustomerVehicleEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var customer = app.MapGroup("/api/v1").RequireAuthorization("Customer");

        customer.MapGet("/me/vehicles", async (ClaimsPrincipal user, ISavedVehicleStore store, CancellationToken ct) =>
        {
            if (!TryReadCaller(user, out var tenantCode, out var customerId)) return Unauthorized();
            var items = await store.ListForCustomerAsync(tenantCode, customerId, ct);
            return Results.Ok(new { data = items.Select(ToDto) });
        });

        customer.MapPost("/me/vehicles", async (SavedVehicleRequest? body, ClaimsPrincipal user, ISavedVehicleStore store, TimeProvider time, CancellationToken ct) =>
        {
            if (!TryReadCaller(user, out var tenantCode, out var customerId)) return Unauthorized();
            if (body is null || string.IsNullOrWhiteSpace(body.Plate)) return BadRequest("VEHICLE_INVALID", "پلاک خودرو الزامی است.");
            var now = time.GetUtcNow();
            var vehicle = new SavedVehicle(Guid.NewGuid(), tenantCode, customerId, body.Plate.Trim(), body.Nickname?.Trim(), body.OwnerNationalId?.Trim(), body.BirthYear, body.Mobile?.Trim(), now, now);
            await store.UpsertAsync(vehicle, ct);
            return Results.Created($"/api/v1/me/vehicles/{vehicle.Id}", new { data = ToDto(vehicle) });
        });

        customer.MapPut("/me/vehicles/{id:guid}", async (Guid id, SavedVehicleRequest? body, ClaimsPrincipal user, ISavedVehicleStore store, TimeProvider time, CancellationToken ct) =>
        {
            if (!TryReadCaller(user, out var tenantCode, out var customerId)) return Unauthorized();
            var existing = await store.FindAsync(tenantCode, customerId, id, ct);
            if (existing is null) return NotFound();
            if (body is null || string.IsNullOrWhiteSpace(body.Plate)) return BadRequest("VEHICLE_INVALID", "پلاک خودرو الزامی است.");
            var updated = existing with { Plate = body.Plate.Trim(), Nickname = body.Nickname?.Trim(), OwnerNationalId = body.OwnerNationalId?.Trim(), BirthYear = body.BirthYear, Mobile = body.Mobile?.Trim(), UpdatedAt = time.GetUtcNow() };
            await store.UpsertAsync(updated, ct);
            return Results.Ok(new { data = ToDto(updated) });
        });

        customer.MapDelete("/me/vehicles/{id:guid}", async (Guid id, ClaimsPrincipal user, ISavedVehicleStore store, CancellationToken ct) =>
        {
            if (!TryReadCaller(user, out var tenantCode, out var customerId)) return Unauthorized();
            return await store.DeleteAsync(tenantCode, customerId, id, ct) ? Results.NoContent() : NotFound();
        });

        return app;
    }

    private static object ToDto(SavedVehicle v) => new { id = v.Id, plate = v.Plate, nickname = v.Nickname, ownerNationalId = v.OwnerNationalId, birthYear = v.BirthYear, mobile = v.Mobile, createdAt = v.CreatedAt, updatedAt = v.UpdatedAt };

    private static bool TryReadCaller(ClaimsPrincipal user, out string tenantCode, out Guid customerId)
    {
        tenantCode = user.FindFirstValue(CustomerJwtIssuer.TenantCodeClaim) ?? string.Empty;
        var idValue = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub");
        customerId = Guid.Empty;
        return !string.IsNullOrWhiteSpace(tenantCode) && Guid.TryParse(idValue, out customerId);
    }

    private static IResult Unauthorized() => Results.Json(new { error = new { code = "AUTH_UNAUTHORIZED", message = "احراز هویت نشده است." } }, statusCode: StatusCodes.Status401Unauthorized);
    private static IResult NotFound() => Results.Json(new { error = new { code = "VEHICLE_NOT_FOUND", message = "خودرو یافت نشد." } }, statusCode: StatusCodes.Status404NotFound);
    private static IResult BadRequest(string code, string message) => Results.Json(new { error = new { code, message } }, statusCode: StatusCodes.Status400BadRequest);
}

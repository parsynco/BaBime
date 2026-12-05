using System.Security.Claims;
using InsuHub.Application.Consent;
using InsuHub.Infrastructure.Identity;

namespace InsuHub.Web.Api;

/// <summary>Customer consent capture (NFR-COMP-002).</summary>
public static class ConsentEndpoints
{
    public static IEndpointRouteBuilder MapConsentEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var customer = app.MapGroup("/api/v1").RequireAuthorization("Customer");

        customer.MapGet("/me/consents", async (
            ClaimsPrincipal user,
            ICustomerConsentService consents,
            CancellationToken ct) =>
        {
            if (!TryReadCaller(user, out var tenantCode, out var customerId))
            {
                return Unauthorized();
            }

            var items = await consents.ListAsync(tenantCode, customerId, ct);
            return Results.Ok(new
            {
                data = items.Select(item => new
                {
                    id = item.Id,
                    kind = item.Kind,
                    version = item.Version,
                    acceptedAt = item.AcceptedAt,
                }),
                kinds = ConsentKinds.All,
            });
        });

        customer.MapPost("/me/consents", async (
            ConsentRequest? body,
            HttpContext http,
            ClaimsPrincipal user,
            ICustomerConsentService consents,
            CancellationToken ct) =>
        {
            if (!TryReadCaller(user, out var tenantCode, out var customerId))
            {
                return Unauthorized();
            }

            var kind = body?.Kind?.Trim().ToLowerInvariant() ?? string.Empty;
            var version = body?.Version?.Trim() ?? string.Empty;
            if (!ConsentKinds.IsKnown(kind) || version.Length is < 1 or > 32)
            {
                return Results.Json(
                    new { error = new { code = "CONSENT_INVALID", message = "نوع یا نسخه رضایت‌نامه معتبر نیست." } },
                    statusCode: StatusCodes.Status400BadRequest);
            }

            var consent = await consents.RecordAsync(
                tenantCode,
                customerId,
                kind,
                version,
                http.Connection.RemoteIpAddress?.ToString(),
                http.Request.Headers.UserAgent.ToString(),
                ct);
            return Results.Ok(new
            {
                data = new
                {
                    id = consent.Id,
                    kind = consent.Kind,
                    version = consent.Version,
                    acceptedAt = consent.AcceptedAt,
                },
            });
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

    private static IResult Unauthorized() => Results.Json(
        new { error = new { code = "UNAUTHORIZED", message = "دسترسی نیازمند ورود است." } },
        statusCode: StatusCodes.Status401Unauthorized);

    private sealed record ConsentRequest(string? Kind, string? Version);
}

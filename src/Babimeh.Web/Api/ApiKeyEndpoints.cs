using Babimeh.Application.Identity;
using Babimeh.Web.Auth;
using Microsoft.AspNetCore.Mvc;

namespace Babimeh.Web.Api;

public static class ApiKeyEndpoints
{
    public static IEndpointRouteBuilder MapApiKeyEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/admin/api-keys")
            .RequireAuthorization(StaffPolicies.TenantAdmin);

        group.MapGet("/", async (
            string tenantCode,
            IApiKeyService service,
            CancellationToken cancellationToken) =>
        {
            var keys = await service.ListAsync(tenantCode, cancellationToken).ConfigureAwait(false);
            return Results.Ok(keys);
        });

        group.MapPost("/", async (
            [FromBody] CreateApiKeyRequest request,
            IApiKeyService service,
            CancellationToken cancellationToken) =>
        {
            var (key, plainText) = await service.CreateAsync(
                request.TenantCode,
                request.Name,
                request.Scopes ?? [],
                request.ExpiresAt,
                cancellationToken).ConfigureAwait(false);

            return Results.Ok(new
            {
                id = key.Id,
                name = key.Name,
                prefix = key.KeyPrefix,
                scopes = key.Scopes,
                expiresAt = key.ExpiresAt,
                plainTextKey = plainText,
            });
        });

        group.MapDelete("/{id:guid}", async (
            Guid id,
            IApiKeyService service,
            CancellationToken cancellationToken) =>
        {
            await service.RevokeAsync(id, cancellationToken).ConfigureAwait(false);
            return Results.NoContent();
        });

        return app;
    }
}

public sealed record CreateApiKeyRequest(
    string TenantCode,
    string Name,
    string[]? Scopes,
    DateTimeOffset? ExpiresAt);

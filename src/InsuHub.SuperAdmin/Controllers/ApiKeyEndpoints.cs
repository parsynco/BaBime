using InsuHub.Application.Common;
using InsuHub.Application.Identity;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Mvc;

namespace InsuHub.Web.Api;

public static class ApiKeyEndpoints
{
    public static IEndpointRouteBuilder MapApiKeyEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/admin/api-keys")
            .RequireAuthorization(StaffPolicies.TenantAdmin);

        group.MapGet("/", async (
            string tenantCode,
            ITenantContext tenantContext,
            IApiKeyService service,
            CancellationToken cancellationToken) =>
        {
            var resolvedTenant = ResolveTenantCode(tenantCode, tenantContext);
            if (resolvedTenant is null)
            {
                return Results.Forbid();
            }

            var keys = await service.ListAsync(resolvedTenant, cancellationToken).ConfigureAwait(false);
            return Results.Ok(keys);
        });

        group.MapPost("/", async (
            [FromBody] CreateApiKeyRequest request,
            ITenantContext tenantContext,
            IApiKeyService service,
            CancellationToken cancellationToken) =>
        {
            var resolvedTenant = ResolveTenantCode(request.TenantCode, tenantContext);
            if (resolvedTenant is null)
            {
                return Results.Forbid();
            }

            var (key, plainText) = await service.CreateAsync(
                resolvedTenant,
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
            ITenantContext tenantContext,
            IApiKeyService service,
            CancellationToken cancellationToken) =>
        {
            var existing = await service.FindByIdAsync(id, cancellationToken).ConfigureAwait(false);
            if (existing is null)
            {
                return Results.NotFound();
            }

            if (!tenantContext.IsPlatformAdmin
                && !string.Equals(existing.TenantCode, tenantContext.TenantCode, StringComparison.Ordinal))
            {
                return Results.Forbid();
            }

            await service.RevokeAsync(id, cancellationToken).ConfigureAwait(false);
            return Results.NoContent();
        });

        return app;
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

public sealed record CreateApiKeyRequest(
    string TenantCode,
    string Name,
    string[]? Scopes,
    DateTimeOffset? ExpiresAt);

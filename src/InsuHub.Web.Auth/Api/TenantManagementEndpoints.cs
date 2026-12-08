using System.Security.Claims;
using InsuHub.Application.Identity;
using InsuHub.Application.Platform;
using InsuHub.Application.Sellers;
using InsuHub.Domain.Identity;
using InsuHub.Infrastructure.Identity;
using Microsoft.Extensions.Options;

namespace InsuHub.Web.Api;

public static class TenantManagementEndpoints
{
    public static IEndpointRouteBuilder MapTenantManagementEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var group = app.MapGroup("/api/v1/platform/management");

        group.MapGet("/health", (IOptions<PlatformOptions> opts) =>
            Results.Ok(new { status = "ok", standalone = opts.Value.Standalone }));

        // All management endpoints require the shared management API key.
        group.MapGet("/sellers", async (
            HttpContext http,
            ISellerService sellers,
            IOptions<PlatformOptions> opts,
            CancellationToken ct) =>
        {
            if (!Authorize(http, opts.Value)) return Unauthorized();
            var tenantCode = http.Request.Headers["X-Tenant-Code"].ToString();
            if (string.IsNullOrWhiteSpace(tenantCode)) tenantCode = opts.Value.DefaultTenantCode;
            var list = await sellers.ListAsync(tenantCode, ct);
            return Results.Ok(new { data = list });
        });

        group.MapPost("/sellers", async (
            HttpContext http,
            CreateSellerCommand cmd,
            ISellerService sellers,
            IOptions<PlatformOptions> opts,
            CancellationToken ct) =>
        {
            if (!Authorize(http, opts.Value)) return Unauthorized();
            var created = await sellers.CreateAsync(cmd, ct);
            return Results.Created($"/api/v1/platform/management/sellers/{created.Id}", new { data = created });
        });

        group.MapGet("/customers", async (
            HttpContext http,
            ISellerService sellers,
            IOptions<PlatformOptions> opts,
            Guid? sellerId,
            CancellationToken ct) =>
        {
            if (!Authorize(http, opts.Value)) return Unauthorized();
            var tenantCode = http.Request.Headers["X-Tenant-Code"].ToString();
            if (string.IsNullOrWhiteSpace(tenantCode)) tenantCode = opts.Value.DefaultTenantCode;
            var list = await sellers.ListCustomersAsync(tenantCode, sellerId, ct);
            return Results.Ok(new { data = list });
        });

        return app;
    }

    private static bool Authorize(HttpContext http, PlatformOptions opts)
    {
        if (string.IsNullOrWhiteSpace(opts.ManagementApiKey)) return false;
        var key = http.Request.Headers["X-Management-Api-Key"].ToString();
        return !string.IsNullOrWhiteSpace(key) && string.Equals(key, opts.ManagementApiKey, StringComparison.Ordinal);
    }

    private static IResult Unauthorized() => Results.Json(
        new { error = new { code = "MANAGEMENT_UNAUTHORIZED", message = "کلید مدیریت نامعتبر است." } },
        statusCode: StatusCodes.Status401Unauthorized);
}
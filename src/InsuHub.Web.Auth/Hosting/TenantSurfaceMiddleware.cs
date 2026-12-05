using InsuHub.Application.Platform;
using InsuHub.Application.Tenancy;
using Microsoft.Extensions.Options;

namespace InsuHub.Web.Hosting;

/// <summary>
///: tenant SPA panel SPA.
/// admin.
/// </summary>
public sealed class TenantSurfaceMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(
        HttpContext context,
        ITenantDirectory tenants,
        ITenantDomainService customDomains,
        IOptions<PlatformOptions> platform)
    {
        if (!IsSurfaceRoot(context.Request))
        {
            await next(context);
            return;
        }

        var code = TenantHost.GetTenantCode(context.Request.Host.Host, platform.Value.BaseDomain)
            ?? await customDomains.ResolveTenantAsync(context.Request.Host.Host, context.RequestAborted);
        if (code is null)
        {
            await next(context);
            return;
        }

        if (code is "panel" or "issuer")
        {
            // Prefer the server-side Razor panel over the legacy SPA assets.
            context.Request.Path = "/issuer";
            await next(context);
            return;
        }

        var tenant = await tenants.FindByCodeAsync(code, context.RequestAborted);
        if (tenant is null || !tenant.IsActive)
        {
            await next(context);
            return;
        }

        context.Request.Path = "/app";
        await next(context);
    }

    private static bool IsSurfaceRoot(HttpRequest request)
    {
        if (!HttpMethods.IsGet(request.Method))
        {
            return false;
        }

        var path = request.Path.Value;
        return path is "/"
            || string.Equals(path, "/index.html", StringComparison.OrdinalIgnoreCase);
    }
}

using System.Security.Claims;
using InsuHub.Application.Identity;

namespace InsuHub.Web.Auth;

/// <summary>
/// Authenticates tenant API calls that carry the X-Api-Key header. The key is validated
/// against the stored hash only (prefix, hash, active, expiry and scope checks), then a
/// ClaimsPrincipal carrying the key tenant and scopes is attached so endpoints keep
/// using claim-based tenant resolution. Requests without a header pass through so the
/// cookie/JWT mechanisms keep deciding access as before.
/// </summary>
public sealed class ApiKeyAuthenticationMiddleware(RequestDelegate next)
{
    public const string HeaderName = "X-Api-Key";
    public const string ScopeClaimType = "api_key_scope";
    public const string KeyIdClaimType = "api_key_id";

    public async Task InvokeAsync(HttpContext context, IApiKeyService apiKeys)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.User.Identity?.IsAuthenticated == true)
        {
            await next(context).ConfigureAwait(false);
            return;
        }

        var plainTextKey = context.Request.Headers[HeaderName].ToString().Trim();
        if (plainTextKey.Length == 0)
        {
            await next(context).ConfigureAwait(false);
            return;
        }

        var scope = ResolveRequiredScope(context.Request.Path);
        var key = await apiKeys.ResolveAsync(plainTextKey, scope, context.RequestAborted).ConfigureAwait(false);
        if (key is null)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            context.Response.ContentType = "application/json; charset=utf-8";
            await context.Response.WriteAsJsonAsync(
                new
                {
                    error = new
                    {
                        code = "API_KEY_INVALID",
                        message = "کلید دسترسی نامعتبر، منقضی یا فاقد مجوز لازم است.",
                    },
                },
                context.RequestAborted).ConfigureAwait(false);
            return;
        }

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, key.Id.ToString()),
            new(ClaimTypes.Name, key.Name),
            new(StaffClaims.TenantCode, key.TenantCode),
            new(KeyIdClaimType, key.Id.ToString()),
        };
        foreach (var keyScope in key.Scopes)
        {
            claims.Add(new Claim(ScopeClaimType, keyScope));
        }

        var identity = new ClaimsIdentity(claims, authenticationType: "ApiKey", ClaimTypes.Name, ClaimTypes.Role);
        context.User = new ClaimsPrincipal(identity);

        await next(context).ConfigureAwait(false);
    }

    private static string ResolveRequiredScope(PathString path)
    {
        if (path.StartsWithSegments("/api/v1/admin"))
        {
            return "admin";
        }

        if (path.StartsWithSegments("/api/v1"))
        {
            return "api";
        }

        return string.Empty;
    }
}

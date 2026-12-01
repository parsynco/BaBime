using System.Security.Claims;
using System.Text.Json;
using Babimeh.Application.Billing;
using Babimeh.Domain.Identity;
using Babimeh.Infrastructure.Identity;

namespace Babimeh.Web.Auth;

/// <summary>FR-BIZ-024: suspended tenants keep their data but lose service access.</summary>
public sealed class SubscriptionEnforcementMiddleware(RequestDelegate next)
{
    private static readonly PathString[] ExemptPrefixes =
    [
        new("/health"),
        new("/api/v1/auth"),
        new("/api/v1/me/notifications"),
        new("/suspended"),
        new("/_framework"),
        new("/assets"),
    ];

    public async Task InvokeAsync(
        HttpContext context,
        ITenantSubscriptionStore subscriptions)
    {
        if (context.User.Identity?.IsAuthenticated != true
            || ExemptPrefixes.Any(prefix => context.Request.Path.StartsWithSegments(prefix)))
        {
            await next(context).ConfigureAwait(false);
            return;
        }

        var tenantCode = context.User.FindFirstValue(StaffClaims.TenantCode)
            ?? context.User.FindFirstValue(CustomerJwtIssuer.TenantCodeClaim);
        if (string.IsNullOrWhiteSpace(tenantCode)
            || context.User.IsInRole(StaffRoles.PlatformAdmin)
            || context.User.IsInRole(StaffRoles.PlatformSupport))
        {
            await next(context).ConfigureAwait(false);
            return;
        }

        var subscription = await subscriptions.FindAsync(tenantCode, context.RequestAborted).ConfigureAwait(false);
        if (subscription is not { IsSuspended: true })
        {
            await next(context).ConfigureAwait(false);
            return;
        }

        if (context.Request.Path.StartsWithSegments("/api"))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            context.Response.ContentType = "application/json; charset=utf-8";
            await context.Response.WriteAsync(
                JsonSerializer.Serialize(new
                {
                    error = new
                    {
                        code = "TENANT_SUSPENDED",
                        message = "دسترسی این کارگزاری به دلیل صورتحساب پرداخت‌نشده معلق است؛ داده‌ها حفظ شده‌اند.",
                    },
                }),
                context.RequestAborted).ConfigureAwait(false);
            return;
        }

        context.Response.Redirect($"/suspended?tenant={Uri.EscapeDataString(tenantCode)}");
    }
}

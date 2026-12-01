using Babimeh.Application.Identity;
using Babimeh.Web.Auth;
using System.Security.Claims;

namespace Babimeh.Web.Api;

public static class LoginHistoryEndpoints
{
    public static IEndpointRouteBuilder MapLoginHistoryEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/me/login-history")
            .RequireAuthorization(StaffPolicies.TenantAdmin);

        group.MapGet("/", async (
            HttpContext httpContext,
            IStaffLoginHistory history,
            CancellationToken cancellationToken) =>
        {
            var email = httpContext.User.FindFirstValue(ClaimTypes.Email)
                ?? httpContext.User.FindFirstValue("email")
                ?? string.Empty;

            if (string.IsNullOrWhiteSpace(email))
            {
                return Results.Unauthorized();
            }

            var items = await history.ListRecentAsync(email, 20, cancellationToken).ConfigureAwait(false);
            return Results.Ok(items.Select(e => new { at = e.At, succeeded = e.Succeeded, ipAddress = e.IpAddress }));
        });

        return app;
    }
}

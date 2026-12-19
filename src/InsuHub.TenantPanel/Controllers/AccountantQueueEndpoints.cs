using System.Security.Claims;
using InsuHub.Application.Common;
using InsuHub.Application.Orders;
using InsuHub.Web.Api;
using InsuHub.Web.Auth;

namespace InsuHub.TenantPanel.Controllers;

public static class AccountantQueueEndpoints
{
    public sealed record RejectRequest(string Reason);

    public static IEndpointRouteBuilder MapAccountantQueueEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var group = app.MapGroup("/api/v1/accountant/queue")
            .RequireAuthorization(StaffPolicies.Finance);

        group.MapGet("/", async (
            ITenantContext tenant,
            IAccountantQueueService queue,
            CancellationToken ct) =>
        {
            if (tenant.TenantCode is not { } tenantCode) return TenantRequired();
            var items = await queue.ListPendingAsync(tenantCode, ct);
            return Results.Ok(new { data = items });
        });

        group.MapPost("/{paymentId:guid}/approve", async (
            Guid paymentId,
            ClaimsPrincipal user,
            ITenantContext tenant,
            IAccountantQueueService queue,
            CancellationToken ct) =>
        {
            if (tenant.TenantCode is not { } tenantCode) return TenantRequired();
            var accountantId = GetUserId(user);
            var ok = await queue.ApproveAsync(tenantCode, paymentId, accountantId, ct);
            return ok ? Results.Ok(new { data = new { approved = true } })
                : Results.NotFound(new { error = new { code = "NOT_FOUND", message = "پرداخت یافت نشد." } });
        });

        group.MapPost("/{paymentId:guid}/reject", async (
            Guid paymentId,
            RejectRequest? body,
            ClaimsPrincipal user,
            ITenantContext tenant,
            IAccountantQueueService queue,
            CancellationToken ct) =>
        {
            if (tenant.TenantCode is not { } tenantCode) return TenantRequired();
            var accountantId = GetUserId(user);
            var reason = body?.Reason ?? string.Empty;
            var ok = await queue.RejectAsync(tenantCode, paymentId, accountantId, reason, ct);
            return ok ? Results.Ok(new { data = new { rejected = true } })
                : Results.NotFound(new { error = new { code = "NOT_FOUND", message = "پرداخت یافت نشد." } });
        });

        return app;
    }

    private static Guid GetUserId(ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var g) ? g : Guid.Empty;

    private static IResult TenantRequired() =>
        Results.Json(new { error = new { code = "TENANT_REQUIRED", message = "کد مستأجر یافت نشد." } },
            statusCode: StatusCodes.Status400BadRequest);
}

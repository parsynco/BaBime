using System.Security.Claims;
using InsuHub.Application.Common;
using InsuHub.Application.Orders;
using InsuHub.Domain.Identity;
using InsuHub.Application.Tenancy;
using InsuHub.Domain.Orders;
using InsuHub.Web.Api;
using InsuHub.Web.Auth;

namespace InsuHub.TenantPanel.Controllers;

public static class FlowEndpoints
{
    public sealed record TransitionRequest(string OrderId, string ToStatus, string? ReasonCode, string? Comment);
    public sealed record ReassignRequest(string OrderId, Guid NewIssuerId, string AllowedStatusesConfig, string Reason, string? Comment);
    public sealed record AddPoolRequest(string Name, bool IsDefault, string? RulesJson, int Priority);
    public sealed record AddPoolMemberRequest(Guid SupportUserId);
    public sealed record CreatePaymentLinkRequest(string OrderId, long Amount, Guid ReasonId, Guid? ProposalId, int ExpirySeconds);
    public sealed record SetConfigRequest(string Key, string ValueJson);
    public sealed record CreateProposalRequest(string OrderId, long Amount, string Reason);
    public sealed record SaveWorkflowRequest(
        IReadOnlyList<WorkflowStatusInput> Statuses,
        IReadOnlyList<WorkflowTransitionInput> Transitions);

    public static IEndpointRouteBuilder MapFlowEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        // Workflow (statuses/transitions/history) - tenant admin
        var workflow = app.MapGroup("/api/v1/workflow").RequireAuthorization(StaffPolicies.TenantAdmin);
        workflow.MapGet("/statuses", async (ITenantContext tenant, IOrderWorkflowService wf, CancellationToken ct) =>
        {
            if (tenant.TenantCode is not { } code) return TenantRequired();
            await wf.EnsureSeededAsync(code, ct);
            var items = await wf.ListStatusesAsync(code, ct);
            return Results.Ok(new { data = items });
        });
        workflow.MapGet("/transitions", async (ITenantContext tenant, IOrderWorkflowService wf, CancellationToken ct) =>
        {
            if (tenant.TenantCode is not { } code) return TenantRequired();
            await wf.EnsureSeededAsync(code, ct);
            var items = await wf.ListTransitionsAsync(code, ct);
            return Results.Ok(new { data = items });
        });
        workflow.MapGet("/history/{orderId}", async (string orderId, IOrderWorkflowService wf, CancellationToken ct) =>
        {
            var items = await wf.ListHistoryAsync(orderId, ct);
            return Results.Ok(new { data = items });
        });
        workflow.MapPut("/", async (SaveWorkflowRequest body, ITenantContext tenant, IOrderWorkflowService wf, CancellationToken ct) =>
        {
            if (tenant.TenantCode is not { } code) return TenantRequired();
            var (ok, error) = await wf.SaveWorkflowAsync(code, body.Statuses, body.Transitions, ct);
            return ok
                ? Results.Ok(new { data = new { saved = true } })
                : Results.BadRequest(new { error = new { code = error, message = "Workflow is not valid." } });
        });
        workflow.MapPost("/transition", async (
            TransitionRequest body,
            ClaimsPrincipal user,
            ITenantContext tenant,
            IOrderStore orders,
            IOrderWorkflowService wf,
            CancellationToken ct) =>
        {
            if (tenant.TenantCode is not { } code) return TenantRequired();
            var order = await orders.FindAsync(code, body.OrderId, ct);
            if (order is null) return Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Order not found." } });
            var ctx = new WorkflowTransitionContext(code, body.OrderId, GetUserId(user), user.FindFirstValue(ClaimTypes.Role) ?? "tenant_admin", body.ReasonCode, body.Comment);
            var (ok, err) = await wf.TransitionAsync(order, body.ToStatus, ctx, ct);
            if (!ok) return Results.BadRequest(new { error = new { code = "TRANSITION_DENIED", message = err } });
            await orders.SaveAsync(order, ct);
            return Results.Ok(new { data = new { transitioned = true, status = order.StatusCode } });
        });

        // Reassignment - tenant admin
        var reassign = app.MapGroup("/api/v1/reassign").RequireAuthorization(StaffPolicies.TenantAdmin);
        reassign.MapPost("/issuer", async (
            ReassignRequest body,
            ClaimsPrincipal user,
            ITenantContext tenant,
            IIssuerReassignmentService svc,
            CancellationToken ct) =>
        {
            if (tenant.TenantCode is not { } code) return TenantRequired();
            var actorId = GetUserId(user);
            var result = await svc.ReassignAsync(code, body.OrderId, body.NewIssuerId, body.AllowedStatusesConfig, body.Reason, body.Comment, actorId, ct);
            return result.Succeeded
                ? Results.Ok(new { data = new { reassigned = true } })
                : Results.BadRequest(new { error = new { code = result.ErrorCode, message = result.ErrorMessage } });
        });

        // Support pools - tenant admin
        var pools = app.MapGroup("/api/v1/pools").RequireAuthorization(StaffPolicies.TenantAdmin);
        pools.MapGet("/", async (ITenantContext tenant, ISupportPoolService svc, CancellationToken ct) =>
        {
            if (tenant.TenantCode is not { } code) return TenantRequired();
            var items = await svc.ListPoolsAsync(code, ct);
            return Results.Ok(new { data = items });
        });
        pools.MapPost("/", async (AddPoolRequest body, ITenantContext tenant, ISupportPoolService svc, CancellationToken ct) =>
        {
            if (tenant.TenantCode is not { } code) return TenantRequired();
            var pool = await svc.AddPoolAsync(code, body.Name, body.IsDefault, body.RulesJson, body.Priority, ct);
            return Results.Ok(new { data = pool });
        });
        pools.MapPost("/{poolId:guid}/members", async (Guid poolId, AddPoolMemberRequest body, ISupportPoolService svc, CancellationToken ct) =>
        {
            await svc.AddMemberAsync(poolId, body.SupportUserId, ct);
            return Results.Ok(new { data = new { added = true } });
        });
        pools.MapDelete("/{poolId:guid}/members/{userId:guid}", async (Guid poolId, Guid userId, ISupportPoolService svc, CancellationToken ct) =>
        {
            await svc.RemoveMemberAsync(poolId, userId, ct);
            return Results.NoContent();
        });

        // Payment links - support/seller/tenant admin
        var links = app.MapGroup("/api/v1/payment-links").RequireAuthorization(StaffPolicies.TenantPanel);
        links.MapGet("/order/{orderId}", async (string orderId, ITenantContext tenant, IPaymentLinkService svc, CancellationToken ct) =>
        {
            if (tenant.TenantCode is not { } code) return TenantRequired();
            var items = await svc.ListForOrderAsync(code, orderId, ct);
            return Results.Ok(new { data = items });
        });
        links.MapPost("/", async (
            CreatePaymentLinkRequest body,
            ClaimsPrincipal user,
            ITenantContext tenant,
            IOrderStore orders,
            IPaymentLinkService svc,
            CancellationToken ct) =>
        {
            if (tenant.TenantCode is not { } code) return TenantRequired();
            var userId = GetUserId(user);
            var role = user.FindFirstValue(ClaimTypes.Role) ?? string.Empty;
            // support may create links only when assigned to the order
            if (role == StaffRoles.Support)
            {
                var order = await orders.FindAsync(code, body.OrderId, ct);
                if (order is null || order.AssignedSupportId != userId)
                    return Results.Forbid();
            }
            else if (role is not (StaffRoles.Seller or StaffRoles.TenantAdmin or StaffRoles.PlatformAdmin))
            {
                return Results.Forbid();
            }
            var link = await svc.CreateAsync(code, body.OrderId, body.Amount, body.ReasonId, body.ProposalId, userId, user.Identity?.Name, body.ExpirySeconds, ct);
            return Results.Ok(new { data = link });
        });

        // Tenant config - tenant admin
        var config = app.MapGroup("/api/v1/config").RequireAuthorization(StaffPolicies.TenantAdmin);
        config.MapGet("/schema", async (ITenantConfigService svc, CancellationToken ct) =>
        {
            var items = await svc.ListSchemaAsync(ct);
            return Results.Ok(new { data = items });
        });
        config.MapGet("/", async (ITenantContext tenant, ITenantConfigService svc, CancellationToken ct) =>
        {
            if (tenant.TenantCode is not { } code) return TenantRequired();
            var items = await svc.ListAsync(code, ct);
            return Results.Ok(new { data = items });
        });
        config.MapGet("/{key}", async (string key, ITenantContext tenant, ITenantConfigService svc, CancellationToken ct) =>
        {
            if (tenant.TenantCode is not { } code) return TenantRequired();
            var value = await svc.GetValueJsonAsync(code, key, ct);
            return Results.Ok(new { data = new { key, value } });
        });
        config.MapPut("/{key}", async (
            string key,
            SetConfigRequest body,
            ClaimsPrincipal user,
            ITenantContext tenant,
            ITenantConfigService svc,
            CancellationToken ct) =>
        {
            if (tenant.TenantCode is not { } code) return TenantRequired();
            await svc.SetAsync(code, key, body.ValueJson, user.Identity?.Name, ct);
            return Results.Ok(new { data = new { updated = true } });
        });

        // Price proposals - seller/issuer/tenant admin
        var proposals = app.MapGroup("/api/v1/proposals").RequireAuthorization(StaffPolicies.TenantPanel);
        proposals.MapGet("/order/{orderId}", async (string orderId, ITenantContext tenant, IPriceProposalService svc, CancellationToken ct) =>
        {
            if (tenant.TenantCode is not { } code) return TenantRequired();
            var items = await svc.ListForOrderAsync(code, orderId, ct);
            return Results.Ok(new { data = items });
        });
        proposals.MapPost("/", async (
            CreateProposalRequest body,
            ClaimsPrincipal user,
            ITenantContext tenant,
            IPriceProposalService svc,
            CancellationToken ct) =>
        {
            if (tenant.TenantCode is not { } code) return TenantRequired();
            var userId = GetUserId(user);
            var p = await svc.CreateAsync(code, body.OrderId, body.Amount, body.Reason, userId, user.Identity?.Name, ct);
            return Results.Ok(new { data = p });
        });
        proposals.MapPost("/{id:guid}/accept", async (Guid id, ITenantContext tenant, IPriceProposalService svc, CancellationToken ct) =>
        {
            if (tenant.TenantCode is not { } code) return TenantRequired();
            var ok = await svc.AcceptAsync(code, id, ct);
            return ok ? Results.Ok(new { data = new { accepted = true } }) : Results.NotFound();
        });
        proposals.MapPost("/{id:guid}/reject", async (Guid id, ITenantContext tenant, IPriceProposalService svc, CancellationToken ct) =>
        {
            if (tenant.TenantCode is not { } code) return TenantRequired();
            var ok = await svc.RejectAsync(code, id, ct);
            return ok ? Results.Ok(new { data = new { rejected = true } }) : Results.NotFound();
        });

        return app;
    }

    private static Guid GetUserId(ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var g) ? g : Guid.Empty;

    private static IResult TenantRequired() =>
        Results.Json(new { error = new { code = "TENANT_REQUIRED", message = "کد مستأجر یافت نشد." } },
            statusCode: StatusCodes.Status400BadRequest);
}

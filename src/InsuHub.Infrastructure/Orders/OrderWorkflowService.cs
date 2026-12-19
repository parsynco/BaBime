using InsuHub.Application.Orders;
using InsuHub.Domain.Orders;
using InsuHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuHub.Infrastructure.Orders;

public sealed class OrderWorkflowService(InsuHubDbContext db, TimeProvider timeProvider) : IOrderWorkflowService
{
    private static readonly (string Code, string Label, bool Terminal, int Sort)[] DefaultStatuses =
    [
        ("pending", "در انتظار", false, 1),
        ("awaiting_accountant_approval", "در انتظار تأیید حسابدار", false, 2),
        ("in_review", "در حال بررسی", false, 3),
        ("issued", "صادر شده", true, 4),
        ("returned_to_support", "برگشت به پشتیبان", false, 5),
        ("returned_to_seller", "برگشت به فروشنده", false, 6),
        ("awaiting_customer_docs", "در انتظار مدارک مشتری", false, 7),
        ("awaiting_customer_price", "در انتظار قیمت مشتری", false, 8),
        ("reassigned_issuer", "صدورگر تغییر یافت", false, 9),
        ("cancelled", "لغو شده", true, 10),
    ];

    private static readonly (string From, string To, string Roles, bool Reason, bool Comment)[] DefaultTransitions =
    [
        ("pending", "awaiting_accountant_approval", "seller", false, false),
        ("pending", "in_review", "seller,platform_admin,tenant_admin", false, false),
        ("pending", "cancelled", "customer,seller,tenant_admin,platform_admin", false, false),
        ("awaiting_accountant_approval", "in_review", "tenant_finance,tenant_admin,platform_admin", false, false),
        ("awaiting_accountant_approval", "returned_to_seller", "tenant_finance,tenant_admin,platform_admin", true, true),
        ("in_review", "issued", "issuance_expert,issuance_supervisor,tenant_admin,platform_admin", false, false),
        ("in_review", "returned_to_support", "issuance_expert,issuance_supervisor,tenant_admin,platform_admin", true, true),
        ("in_review", "returned_to_seller", "issuance_expert,issuance_supervisor,tenant_admin,platform_admin", true, true),
        ("in_review", "awaiting_customer_docs", "issuance_expert,issuance_supervisor,tenant_admin,platform_admin", true, false),
        ("in_review", "awaiting_customer_price", "issuance_expert,issuance_supervisor,seller,support,tenant_admin,platform_admin", true, false),
        ("returned_to_support", "in_review", "support,tenant_admin,platform_admin", true, true),
        ("returned_to_support", "returned_to_seller", "support,tenant_admin,platform_admin", true, true),
        ("returned_to_seller", "in_review", "seller,tenant_admin,platform_admin", true, true),
        ("returned_to_seller", "returned_to_support", "seller,tenant_admin,platform_admin", true, true),
        ("awaiting_customer_docs", "in_review", "customer,tenant_admin,platform_admin", false, false),
        ("awaiting_customer_price", "in_review", "customer,tenant_admin,platform_admin", false, false),
        ("awaiting_customer_price", "cancelled", "customer,tenant_admin,platform_admin", false, false),
        ("reassigned_issuer", "in_review", "issuance_expert,issuance_supervisor,tenant_admin,platform_admin", false, false),
    ];

    public async Task EnsureSeededAsync(string tenantCode, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(tenantCode)) return;
        tenantCode = tenantCode.Trim().ToLowerInvariant();

        var hasStatuses = await db.OrderStatusDefinitions.AnyAsync(s => s.TenantCode == tenantCode, cancellationToken).ConfigureAwait(false);
        if (!hasStatuses)
        {
            foreach (var status in DefaultStatuses)
            {
                db.OrderStatusDefinitions.Add(new OrderStatusDefinition
                {
                    TenantCode = tenantCode,
                    Code = status.Code,
                    Label = status.Label,
                    IsTerminal = status.Terminal,
                    SortOrder = status.Sort,
                });
            }
        }

        var hasTransitions = await db.OrderTransitionDefinitions.AnyAsync(t => t.TenantCode == tenantCode, cancellationToken).ConfigureAwait(false);
        if (!hasTransitions)
        {
            foreach (var transition in DefaultTransitions)
            {
                db.OrderTransitionDefinitions.Add(new OrderTransitionDefinition
                {
                    TenantCode = tenantCode,
                    FromCode = transition.From,
                    ToCode = transition.To,
                    AllowedRoles = transition.Roles,
                    RequiresReason = transition.Reason,
                    RequiresComment = transition.Comment,
                });
            }
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<OrderStatusDefinition>> ListStatusesAsync(string tenantCode, CancellationToken cancellationToken = default)
    {
        await EnsureSeededAsync(tenantCode, cancellationToken).ConfigureAwait(false);
        return await db.OrderStatusDefinitions
            .AsNoTracking()
            .Where(s => s.TenantCode == tenantCode)
            .OrderBy(s => s.SortOrder)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<OrderTransitionDefinition>> ListTransitionsAsync(string tenantCode, CancellationToken cancellationToken = default)
    {
        await EnsureSeededAsync(tenantCode, cancellationToken).ConfigureAwait(false);
        return await db.OrderTransitionDefinitions
            .AsNoTracking()
            .Where(t => t.TenantCode == tenantCode)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<(bool Success, string? Error)> TransitionAsync(
        Order order,
        string toStatus,
        WorkflowTransitionContext context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(order);
        if (string.IsNullOrWhiteSpace(toStatus))
        {
            return (false, "TARGET_STATUS_REQUIRED");
        }

        await EnsureSeededAsync(context.TenantCode, cancellationToken).ConfigureAwait(false);

        var transition = await db.OrderTransitionDefinitions
            .FirstOrDefaultAsync(t =>
                t.TenantCode == context.TenantCode &&
                t.FromCode == order.StatusCode &&
                t.ToCode == toStatus, cancellationToken)
            .ConfigureAwait(false);

        if (transition is null)
        {
            return (false, "TRANSITION_NOT_ALLOWED");
        }

        var allowedRoles = transition.AllowedRoles
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (!allowedRoles.Contains(context.Role, StringComparer.Ordinal))
        {
            return (false, "ROLE_NOT_ALLOWED");
        }

        if (transition.RequiresReason && string.IsNullOrWhiteSpace(context.ReasonCode))
        {
            return (false, "REASON_REQUIRED");
        }

        if (transition.RequiresComment && string.IsNullOrWhiteSpace(context.Comment))
        {
            return (false, "COMMENT_REQUIRED");
        }

        var fromStatus = order.StatusCode;
        order.SetStatusCode(toStatus);
        if (toStatus is "issued" or "cancelled")
        {
            order.SetCompleted(true);
        }

        db.OrderTransitions.Add(new OrderTransition
        {
            OrderId = order.Id,
            TenantCode = context.TenantCode,
            FromStatus = fromStatus,
            ToStatus = toStatus,
            ByUserId = context.UserId,
            ByRole = context.Role,
            Type = "status",
            ReasonCode = context.ReasonCode,
            Comment = context.Comment,
            At = timeProvider.GetUtcNow(),
        });

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return (true, null);
    }

    public async Task<IReadOnlyList<OrderTransition>> ListHistoryAsync(string orderId, CancellationToken cancellationToken = default)
        => await db.OrderTransitions
            .AsNoTracking()
            .Where(t => t.OrderId == orderId)
            .OrderBy(t => t.At)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<(bool Success, string? Error)> SaveWorkflowAsync(
        string tenantCode,
        IReadOnlyList<WorkflowStatusInput> statuses,
        IReadOnlyList<WorkflowTransitionInput> transitions,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(tenantCode)) return (false, "TENANT_REQUIRED");
        tenantCode = tenantCode.Trim().ToLowerInvariant();

        var error = WorkflowValidation.Validate(statuses, transitions);
        if (error is not null) return (false, error);

        var existingStatuses = await db.OrderStatusDefinitions
            .Where(s => s.TenantCode == tenantCode)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        db.OrderStatusDefinitions.RemoveRange(existingStatuses);

        var existingTransitions = await db.OrderTransitionDefinitions
            .Where(t => t.TenantCode == tenantCode)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        db.OrderTransitionDefinitions.RemoveRange(existingTransitions);

        foreach (var s in statuses)
        {
            db.OrderStatusDefinitions.Add(new OrderStatusDefinition
            {
                TenantCode = tenantCode,
                Code = s.Code.Trim(),
                Label = s.Label.Trim(),
                IsTerminal = s.IsTerminal,
                SortOrder = s.SortOrder,
            });
        }
        foreach (var t in transitions)
        {
            db.OrderTransitionDefinitions.Add(new OrderTransitionDefinition
            {
                TenantCode = tenantCode,
                FromCode = t.FromCode.Trim(),
                ToCode = t.ToCode.Trim(),
                AllowedRoles = string.Join(',', (t.AllowedRoles ?? string.Empty)
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Distinct(StringComparer.Ordinal)),
                RequiresReason = t.RequiresReason,
                RequiresComment = t.RequiresComment,
            });
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return (true, null);
    }
}
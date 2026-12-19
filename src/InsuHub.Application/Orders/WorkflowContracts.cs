using InsuHub.Domain.Orders;

namespace InsuHub.Application.Orders;

public sealed record WorkflowTransitionContext(
    string TenantCode,
    string OrderId,
    Guid? UserId,
    string Role,
    string? ReasonCode = null,
    string? Comment = null);

public interface IOrderWorkflowService
{
    /// <summary>Ensures the tenant has the doc 23/25 workflow seeded.</summary>
    Task EnsureSeededAsync(string tenantCode, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<OrderStatusDefinition>> ListStatusesAsync(string tenantCode, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<OrderTransitionDefinition>> ListTransitionsAsync(string tenantCode, CancellationToken cancellationToken = default);

    /// <summary>Attempts a transition. Returns (success, error).</summary>
    Task<(bool Success, string? Error)> TransitionAsync(
        Order order,
        string toStatus,
        WorkflowTransitionContext context,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<OrderTransition>> ListHistoryAsync(string orderId, CancellationToken cancellationToken = default);

    /// <summary>Replaces the tenant workflow after validation. Returns (success, error).</summary>
    Task<(bool Success, string? Error)> SaveWorkflowAsync(
        string tenantCode,
        IReadOnlyList<WorkflowStatusInput> statuses,
        IReadOnlyList<WorkflowTransitionInput> transitions,
        CancellationToken cancellationToken = default);
}

public sealed record WorkflowStatusInput(string Code, string Label, bool IsTerminal, int SortOrder);

public sealed record WorkflowTransitionInput(string FromCode, string ToCode, string AllowedRoles, bool RequiresReason, bool RequiresComment);

public static class WorkflowValidation
{
    public static readonly IReadOnlySet<string> ValidRoles = new HashSet<string>(StringComparer.Ordinal)
    {
        "customer", "seller", "tenant_finance", "issuance_expert", "issuance_supervisor",
        "support", "tenant_admin", "platform_admin", "platform_support",
    };

    /// <summary>Returns null when the workflow is valid, else an error code.</summary>
    public static string? Validate(IReadOnlyList<WorkflowStatusInput> statuses, IReadOnlyList<WorkflowTransitionInput> transitions)
    {
        if (statuses.Count == 0) return "STATUS_REQUIRED";

        var codes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var s in statuses)
        {
            if (string.IsNullOrWhiteSpace(s.Code)) return "STATUS_CODE_REQUIRED";
            var code = s.Code.Trim();
            if (!System.Text.RegularExpressions.Regex.IsMatch(code, "^[a-z][a-z0-9_]*$")) return "STATUS_CODE_INVALID";
            if (!codes.Add(code)) return "DUPLICATE_STATUS_CODE";
            if (string.IsNullOrWhiteSpace(s.Label)) return "STATUS_LABEL_REQUIRED";
        }

        if (!codes.Contains("issued")) return "TERMINAL_STATE_ISSUED_REQUIRED";
        if (!codes.Contains("cancelled")) return "TERMINAL_STATE_CANCELLED_REQUIRED";
        if (!statuses.Any(s => s.Code.Trim() == "issued" && s.IsTerminal)) return "ISSUED_MUST_BE_TERMINAL";
        if (!statuses.Any(s => s.Code.Trim() == "cancelled" && s.IsTerminal)) return "CANCELLED_MUST_BE_TERMINAL";

        var seen = new HashSet<(string, string)>();
        foreach (var t in transitions)
        {
            if (string.IsNullOrWhiteSpace(t.FromCode) || !codes.Contains(t.FromCode.Trim())) return "TRANSITION_FROM_UNKNOWN";
            if (string.IsNullOrWhiteSpace(t.ToCode) || !codes.Contains(t.ToCode.Trim())) return "TRANSITION_TO_UNKNOWN";
            var from = t.FromCode.Trim();
            var to = t.ToCode.Trim();
            if (!seen.Add((from, to))) return "DUPLICATE_TRANSITION";

            var roles = (t.AllowedRoles ?? string.Empty)
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (roles.Length == 0) return "TRANSITION_ROLES_REQUIRED";
            foreach (var role in roles)
            {
                if (!ValidRoles.Contains(role)) return "TRANSITION_ROLE_INVALID";
            }
        }

        return null;
    }
}
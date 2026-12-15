using InsuHub.Domain.Policies;

namespace InsuHub.Application.Policies;

/// <summary>FR-POL-006: staff-initiated policy cancellation or endorsement.</summary>
public sealed record PolicyChangeCommand(
    string TenantCode,
    Guid PolicyId,
    Guid ActorId,
    string ActorName,
    string Reason);

public sealed record PolicyEndorsementCommand(
    string TenantCode,
    Guid PolicyId,
    Guid ActorId,
    string ActorName,
    string? VehiclePlate,
    string? OwnerNationalId);

public sealed record PolicyChangeResult(
    bool Succeeded,
    Policy? Policy,
    bool RefundSucceeded,
    string? ErrorCode,
    string? ErrorMessage)
{
    public static PolicyChangeResult Ok(Policy policy, bool refundSucceeded = true) =>
        new(true, policy, refundSucceeded, null, null);

    public static PolicyChangeResult Fail(string code, string message) =>
        new(false, null, false, code, message);
}

public interface IPolicyLifecycleService
{
    /// <summary>Cancels the policy, refunds any confirmed order payment, and regenerates the document.</summary>
    Task<PolicyChangeResult> CancelAsync(
        PolicyChangeCommand command,
        CancellationToken cancellationToken = default);

    /// <summary>Updates plate/owner data, regenerates the policy document, and audits the change.</summary>
    Task<PolicyChangeResult> EndorseAsync(
        PolicyEndorsementCommand command,
        CancellationToken cancellationToken = default);

    /// <summary>FR-ADM-011: rebuilds the stored PDF document for an existing policy without changing its data.</summary>
    Task<PolicyChangeResult> RebuildDocumentAsync(
        string tenantCode,
        Guid policyId,
        Guid actorId,
        CancellationToken cancellationToken = default);
}

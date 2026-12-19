namespace InsuHub.Domain.Tenancy;

/// <summary>
/// A reason a tenant allows for creating a payment link (doc 12, rule R27).
/// Reasons are tenant-specific and managed by Tenant Admin.
/// </summary>
public sealed class PaymentLinkReason
{
    public Guid Id { get; init; } = Guid.NewGuid();

    public required string TenantCode { get; init; }

    public required string Code { get; init; }

    public required string Label { get; init; }

    public bool Active { get; set; } = true;

    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}
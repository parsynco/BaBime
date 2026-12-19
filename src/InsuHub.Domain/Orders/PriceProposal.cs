namespace InsuHub.Domain.Orders;

public sealed class PriceProposal
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string TenantCode { get; init; }
    public required string OrderId { get; init; }
    public long Amount { get; init; }
    public required string Reason { get; init; }
    /// <summary>pending, accepted, rejected, cancelled</summary>
    public string Status { get; set; } = "pending";
    public Guid? CreatedByUserId { get; init; }
    public string? CreatedByRole { get; init; }
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ResolvedAt { get; set; }
}

public sealed class PaymentLink
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string TenantCode { get; init; }
    public required string OrderId { get; init; }
    public Guid? ProposalId { get; init; }
    public long Amount { get; init; }
    public required Guid ReasonId { get; init; }
    public string? ReasonCode { get; init; }
    public string TokenHash { get; set; } = string.Empty;
    /// <summary>Plain token, only set in memory on creation/resend; never persisted.</summary>
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public string? Token { get; set; }
    public string Status { get; set; } = "active";
    public DateTimeOffset ExpiresAt { get; set; }
    public int ResendCount { get; set; }
    public Guid? CreatedByUserId { get; init; }
    public string? CreatedByRole { get; init; }
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
}
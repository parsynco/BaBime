namespace InsuHub.Domain.Orders;

public sealed class OrderStatusDefinition
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string TenantCode { get; init; }
    public required string Code { get; init; }
    public required string Label { get; set; }
    public bool IsTerminal { get; set; }
    public int SortOrder { get; set; }
}

public sealed class OrderTransitionDefinition
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string TenantCode { get; init; }
    public required string FromCode { get; init; }
    public required string ToCode { get; init; }
    /// <summary>Comma-separated role names, e.g. "seller,support".</summary>
    public required string AllowedRoles { get; init; }
    public bool RequiresReason { get; init; }
    public bool RequiresComment { get; init; }
}

public sealed class OrderTransition
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string OrderId { get; init; }
    public required string TenantCode { get; init; }
    public required string FromStatus { get; init; }
    public required string ToStatus { get; init; }
    public Guid? ByUserId { get; init; }
    public string? ByRole { get; init; }
    /// <summary>status, reassign_issuer, forward</summary>
    public string Type { get; init; } = "status";
    public string? ReasonCode { get; init; }
    public string? Comment { get; init; }
    public Guid? FromIssuerId { get; init; }
    public Guid? ToIssuerId { get; init; }
    public DateTimeOffset At { get; init; } = DateTimeOffset.UtcNow;
}
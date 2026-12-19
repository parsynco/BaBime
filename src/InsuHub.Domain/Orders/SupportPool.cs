namespace InsuHub.Domain.Orders;

public sealed class SupportPool
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string TenantCode { get; init; }
    public required string Name { get; init; }
    public bool IsDefault { get; init; }
    public string? RulesJson { get; init; }
    public int Priority { get; init; }
}

public sealed class PoolMember
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid PoolId { get; init; }
    public Guid SupportUserId { get; init; }
}
namespace Babimeh.Domain.Auditing;

/// <summary>
/// append-only..
/// </summary>
public sealed class AuditLog
{
    public long Id { get; init; }

    public string? TenantCode { get; init; }

    public Guid? ActorId { get; init; }

    public string? ActorEmail { get; init; }

    public required string Action { get; init; }

    public string? EntityType { get; init; }

    public string? EntityId { get; init; }

    public required string Summary { get; init; }

    public string? IpAddress { get; init; }

    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
}

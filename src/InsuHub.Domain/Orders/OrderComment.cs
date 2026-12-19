namespace InsuHub.Domain.Orders;

public sealed class OrderComment
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string OrderId { get; init; }
    public required string TenantCode { get; init; }
    public Guid? AuthorUserId { get; init; }
    public string? AuthorRole { get; init; }
    /// <summary>note, call_log, system</summary>
    public string Type { get; init; } = "note";
    public required string Body { get; init; }
    public DateTimeOffset At { get; init; } = DateTimeOffset.UtcNow;
}

public sealed class OrderDocument
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string OrderId { get; init; }
    public required string TenantCode { get; init; }
    public Guid? UploadedBy { get; init; }
    public string? UploadedByRole { get; init; }
    public required string FileUrl { get; init; }
    public DateTimeOffset At { get; init; } = DateTimeOffset.UtcNow;
}
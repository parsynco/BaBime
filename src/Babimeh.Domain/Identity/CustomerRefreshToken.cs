namespace Babimeh.Domain.Identity;

public sealed class CustomerRefreshToken
{
    public Guid Id { get; init; } = Guid.NewGuid();

    public required Guid CustomerUserId { get; init; }

    public required string TenantCode { get; init; }

    public required string TokenHash { get; init; }

    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;

    public DateTimeOffset ExpiresAt { get; init; }

    public DateTimeOffset? RevokedAt { get; set; }

    public string? ReplacedByTokenHash { get; set; }

    public bool IsActive(DateTimeOffset now) => RevokedAt is null && now < ExpiresAt;
}

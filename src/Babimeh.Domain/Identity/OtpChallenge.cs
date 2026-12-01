namespace Babimeh.Domain.Identity;

public sealed class OtpChallenge
{
    public Guid Id { get; init; } = Guid.NewGuid();

    public required string TenantCode { get; init; }

    public required string PhoneNumber { get; init; }

    public required string CodeHash { get; init; }

    public required string Purpose { get; init; }

    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;

    public DateTimeOffset ExpiresAt { get; init; }

    public int Attempts { get; set; }

    public int MaxAttempts { get; init; } = 3;

    public DateTimeOffset? ConsumedAt { get; set; }

    public bool IsConsumed => ConsumedAt.HasValue;

    public bool IsExpired(DateTimeOffset now) => now >= ExpiresAt;

    public bool CanVerify(DateTimeOffset now) => !IsConsumed && !IsExpired(now) && Attempts < MaxAttempts;
}

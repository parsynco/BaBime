namespace Babimeh.Domain.Identity;

/// <summary>
/// single-use staff (FR-RBAC-006).
///.
/// </summary>
public sealed class StaffInvitation
{
    private StaffInvitation()
    {
    }

    public Guid Id { get; private set; }

    public Guid UserId { get; private set; }

    public string TenantCode { get; private set; } = string.Empty;

    public string TokenHash { get; private set; } = string.Empty;

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static StaffInvitation Create(
        Guid userId,
        string tenantCode,
        string tokenHash,
        DateTimeOffset expiresAt,
        DateTimeOffset createdAt)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(userId, Guid.Empty);
        // Platform users have no tenant; the empty code keeps tenant invitations normalized.
        tenantCode ??= string.Empty;

        var normalizedHash = (tokenHash ?? string.Empty).Trim().ToLowerInvariant();
        if (normalizedHash.Length != 64 || !normalizedHash.All(Uri.IsHexDigit))
        {
            throw new ArgumentException("Token hash must be a SHA-256 hex string.", nameof(tokenHash));
        }

        if (expiresAt <= createdAt)
        {
            throw new ArgumentOutOfRangeException(nameof(expiresAt), "Invitation expiry must be after creation.");
        }

        return new StaffInvitation
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            TenantCode = tenantCode.Trim().ToLowerInvariant(),
            TokenHash = normalizedHash,
            ExpiresAt = expiresAt,
            CreatedAt = createdAt,
        };
    }

    public bool IsExpired(DateTimeOffset at) => ExpiresAt <= at;
}

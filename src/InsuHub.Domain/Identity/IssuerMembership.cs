namespace InsuHub.Domain.Identity;

/// <summary>
/// Links an Issuer Panel user (issuer or support) to a tenant they serve.
/// One user can serve many tenants (doc 27, rule R6).
/// </summary>
public sealed class IssuerMembership
{
    public Guid Id { get; init; } = Guid.NewGuid();

    public required Guid UserId { get; init; }

    public required string TenantCode { get; init; }

    public IssuerMembershipStatus Status { get; set; } = IssuerMembershipStatus.Active;

    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
}

public enum IssuerMembershipStatus
{
    Active = 0,
    Suspended = 1,
}
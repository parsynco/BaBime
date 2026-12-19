using InsuHub.Domain.Identity;

namespace InsuHub.Application.Identity;

/// <summary>
/// Manages the link between an Issuer Panel user (issuer or support) and a tenant they serve (doc 27, rule R6).
/// One user can serve many tenants.
/// </summary>
public interface IIssuerMembershipService
{
    Task<IssuerMembership> AddAsync(
        Guid userId,
        string tenantCode,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<IssuerMembership>> ListForTenantAsync(
        string tenantCode,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<IssuerMembership>> ListForUserAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<bool> IsActiveAsync(
        Guid userId,
        string tenantCode,
        CancellationToken cancellationToken = default);

    Task<bool> SuspendAsync(
        Guid userId,
        string tenantCode,
        CancellationToken cancellationToken = default);

    Task<bool> ActivateAsync(
        Guid userId,
        string tenantCode,
        CancellationToken cancellationToken = default);
}
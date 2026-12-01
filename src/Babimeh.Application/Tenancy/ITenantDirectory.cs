using Babimeh.Domain.Tenancy;

namespace Babimeh.Application.Tenancy;

/// <summary>
/// tenant API.
/// connection string PostgreSQL
/// config-driven.
/// </summary>
public interface ITenantDirectory
{
    Task<Tenant?> FindByCodeAsync(string code, CancellationToken cancellationToken = default);

    /// <summary> Platform admin.</summary>
    Task<IReadOnlyList<Tenant>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary> tenant..</summary>
    Task CreateAsync(Tenant tenant, CancellationToken cancellationToken = default);

    /// <summary> / false.</summary>
    Task<bool> UpdateAsync(Tenant tenant, CancellationToken cancellationToken = default);
}

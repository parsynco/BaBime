using Babimeh.Application.Tenancy;
using Babimeh.Domain.Tenancy;
using Microsoft.Extensions.Options;

namespace Babimeh.Infrastructure.Tenancy;

/// <summary>
/// fallback connection string (/).
/// <c>EfTenantDirectory</c> PostgreSQL
/// fail-fast startup.
/// </summary>
public sealed class InMemoryTenantDirectory : ITenantDirectory
{
    private readonly object _gate = new();
    private readonly Dictionary<string, Tenant> _tenants;

    public InMemoryTenantDirectory(IOptions<TenantSeedOptions> options)
    {
        var tenants = new Dictionary<string, Tenant>(StringComparer.Ordinal);

        foreach (var seed in options.Value.Tenants)
        {
            var code = Tenant.NormalizeCode(seed.Code);
            if (code.Length == 0)
            {
                throw new InvalidOperationException("Platform:Tenants contains a tenant with an empty code.");
            }

            if (!Enum.TryParse<TenantStatus>(seed.Status, ignoreCase: true, out var status))
            {
                throw new InvalidOperationException(
                    $"Tenant '{code}' has unknown status '{seed.Status}'. Use trial, active or suspended.");
            }

            var tenant = new Tenant
            {
                Code = code,
                Status = status,
                CustomDomain = seed.CustomDomain,
                Branding = new TenantBranding
                {
                    DisplayName = seed.DisplayName,
                    PrimaryColor = seed.PrimaryColor,
                    SecondaryColor = seed.SecondaryColor,
                    LogoUrl = seed.LogoUrl,
                    SupportPhone = seed.SupportPhone,
                },
            };

            if (!tenants.TryAdd(code, tenant))
            {
                throw new InvalidOperationException($"Duplicate tenant code '{code}' in Platform:Tenants.");
            }
        }

        _tenants = tenants;
    }

    public Task<Tenant?> FindByCodeAsync(string code, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            _tenants.TryGetValue(Tenant.NormalizeCode(code), out var tenant);
            return Task.FromResult(tenant);
        }
    }

    public Task<IReadOnlyList<Tenant>> ListAsync(CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            IReadOnlyList<Tenant> tenants = _tenants.Values
                .OrderBy(tenant => tenant.Branding.DisplayName, StringComparer.Ordinal)
                .ToArray();

            return Task.FromResult(tenants);
        }
    }

    public Task CreateAsync(Tenant tenant, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tenant);

        lock (_gate)
        {
            if (!_tenants.TryAdd(tenant.Code, tenant))
            {
                throw new InvalidOperationException($"Tenant '{tenant.Code}' already exists.");
            }
        }

        return Task.CompletedTask;
    }

    public Task<bool> UpdateAsync(Tenant tenant, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tenant);

        lock (_gate)
        {
            if (!_tenants.ContainsKey(tenant.Code))
            {
                return Task.FromResult(false);
            }

            _tenants[tenant.Code] = tenant;
            return Task.FromResult(true);
        }
    }
}

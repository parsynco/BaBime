using InsuHub.Application.Tenancy;
using InsuHub.Domain.Tenancy;

namespace InsuHub.Infrastructure.Tenancy;

/// <summary> onboarding /.</summary>
public sealed class InMemoryTenantOnboardingStore : ITenantOnboardingStore
{
    private readonly object _gate = new();
    private readonly Dictionary<string, TenantOnboarding> _rows = new(StringComparer.Ordinal);

    public Task<TenantOnboarding?> FindAsync(
        string tenantCode,
        CancellationToken cancellationToken = default)
    {
        var code = Tenant.NormalizeCode(tenantCode);
        lock (_gate)
        {
            _rows.TryGetValue(code, out var onboarding);
            return Task.FromResult(onboarding);
        }
    }

    public Task<IReadOnlyDictionary<string, TenantOnboarding>> ListByTenantCodesAsync(
        IReadOnlyList<string> tenantCodes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tenantCodes);
        var codes = tenantCodes
            .Select(Tenant.NormalizeCode)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        lock (_gate)
        {
            var result = new Dictionary<string, TenantOnboarding>(StringComparer.Ordinal);
            foreach (var code in codes)
            {
                if (_rows.TryGetValue(code, out var onboarding))
                {
                    result[code] = onboarding;
                }
            }

            return Task.FromResult<IReadOnlyDictionary<string, TenantOnboarding>>(result);
        }
    }

    public Task UpsertAsync(
        TenantOnboarding onboarding,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(onboarding);
        lock (_gate)
        {
            _rows[onboarding.TenantCode] = onboarding;
        }

        return Task.CompletedTask;
    }
}

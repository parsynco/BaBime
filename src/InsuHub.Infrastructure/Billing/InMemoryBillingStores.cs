using InsuHub.Application.Billing;
using InsuHub.Domain.Billing;

namespace InsuHub.Infrastructure.Billing;

/// <summary> /.</summary>
public sealed class InMemorySubscriptionPlanStore : ISubscriptionPlanStore
{
    private readonly object _gate = new();
    private readonly Dictionary<string, SubscriptionPlan> _plans;

    public InMemorySubscriptionPlanStore(TimeProvider timeProvider)
    {
        _plans = DefaultPlans.Create(timeProvider.GetUtcNow())
            .ToDictionary(plan => plan.Code, StringComparer.Ordinal);
    }

    public Task<IReadOnlyList<SubscriptionPlan>> ListAsync(CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            return Task.FromResult<IReadOnlyList<SubscriptionPlan>>(
                _plans.Values.OrderBy(plan => plan.Code, StringComparer.Ordinal).ToArray());
        }
    }

    public Task<SubscriptionPlan?> FindAsync(string code, CancellationToken cancellationToken = default)
    {
        var normalized = SubscriptionPlan.NormalizeCode(code);
        lock (_gate)
        {
            _plans.TryGetValue(normalized, out var plan);
            return Task.FromResult(plan);
        }
    }

    public Task AddAsync(SubscriptionPlan plan, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);
        lock (_gate)
        {
            if (!_plans.TryAdd(plan.Code, plan))
            {
                throw new InvalidOperationException($"Plan '{plan.Code}' already exists.");
            }
        }

        return Task.CompletedTask;
    }

    public Task<bool> UpdateAsync(SubscriptionPlan plan, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);
        lock (_gate)
        {
            if (!_plans.ContainsKey(plan.Code))
            {
                return Task.FromResult(false);
            }

            _plans[plan.Code] = plan;
            return Task.FromResult(true);
        }
    }
}

public sealed class InMemoryTenantSubscriptionStore : ITenantSubscriptionStore
{
    private readonly object _gate = new();
    private readonly Dictionary<string, TenantSubscription> _subscriptions = new(StringComparer.Ordinal);

    public Task<TenantSubscription?> FindAsync(string tenantCode, CancellationToken cancellationToken = default)
    {
        var code = (tenantCode ?? string.Empty).Trim().ToLowerInvariant();
        lock (_gate)
        {
            _subscriptions.TryGetValue(code, out var subscription);
            return Task.FromResult(subscription);
        }
    }

    public Task<IReadOnlyList<TenantSubscription>> ListAsync(CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            return Task.FromResult<IReadOnlyList<TenantSubscription>>(
                _subscriptions.Values
                    .OrderBy(subscription => subscription.TenantCode, StringComparer.Ordinal)
                    .ToArray());
        }
    }

    public Task UpsertAsync(TenantSubscription subscription, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        lock (_gate)
        {
            _subscriptions[subscription.TenantCode] = subscription;
        }

        return Task.CompletedTask;
    }
}

/// <summary>. O7 ().</summary>
public static class DefaultPlans
{
    public static IEnumerable<SubscriptionPlan> Create(DateTimeOffset? createdAt = null) =>
    [
        SubscriptionPlan.Create(
            "basic",
            "پایه",
            monthlyPrice: 0,
            annualPrice: 0,
            maxUsers: 5,
            maxCasesPerMonth: 1_000,
            ocrQuota: 500,
            smsQuota: 1_000,
            modules: "third_party",
            isActive: true,
            createdAt: createdAt),
        SubscriptionPlan.Create(
            "pro",
            "حرفه‌ای",
            monthlyPrice: 0,
            annualPrice: 0,
            maxUsers: 20,
            maxCasesPerMonth: 10_000,
            ocrQuota: 5_000,
            smsQuota: 10_000,
            modules: "third_party,body",
            isActive: true,
            createdAt: createdAt),
        SubscriptionPlan.Create(
            "enterprise",
            "سازمانی",
            monthlyPrice: 0,
            annualPrice: 0,
            maxUsers: null,
            maxCasesPerMonth: null,
            ocrQuota: null,
            smsQuota: null,
            modules: "third_party,body,fire",
            isActive: true,
            createdAt: createdAt),
        SubscriptionPlan.Create(
            "oem",
            "OEM / وایت‌لیبل",
            monthlyPrice: 0,
            annualPrice: 0,
            maxUsers: null,
            maxCasesPerMonth: null,
            ocrQuota: null,
            smsQuota: null,
            modules: "third_party,body,fire,custom",
            isActive: true,
            createdAt: createdAt),
    ];
}

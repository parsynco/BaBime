using System.Collections.Concurrent;
using Babimeh.Application.Billing;
using Babimeh.Domain.Tenancy;

namespace Babimeh.Infrastructure.Billing;

/// <summary>
/// OCR/SMS.
/// UTC <see cref="EfConsumptionCounter"/>
///.
/// </summary>
public sealed class InMemoryConsumptionCounter(TimeProvider timeProvider) : IConsumptionCounter
{
    private readonly ConcurrentDictionary<(string Tenant, string Kind, string Period), int> _counts = new();

    public Task RecordAsync(
        string tenantCode,
        string kind,
        int amount = 1,
        CancellationToken cancellationToken = default)
    {
        if (amount <= 0)
        {
            return Task.CompletedTask;
        }

        var key = Key(tenantCode, kind);
        _counts.AddOrUpdate(key, amount, (_, current) => current + amount);
        return Task.CompletedTask;
    }

    public Task<int> GetMonthlyAsync(
        string tenantCode,
        string kind,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(_counts.TryGetValue(Key(tenantCode, kind), out var count) ? count : 0);

    private (string Tenant, string Kind, string Period) Key(string tenantCode, string kind)
    {
        var now = timeProvider.GetUtcNow();
        return (
            Tenant.NormalizeCode(tenantCode),
            (kind ?? string.Empty).Trim().ToLowerInvariant(),
            $"{now.Year:D4}-{now.Month:D2}");
    }
}

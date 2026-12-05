using InsuHub.Application.Billing;
using InsuHub.Domain.Billing;

namespace InsuHub.Infrastructure.Billing;


/// <summary>.</summary>
public sealed class InMemoryInvoiceStore : IInvoiceStore
{
    private readonly Lock _gate = new();
    private readonly List<SubscriptionInvoice> _invoices = [];
    private long _lastNumber;

    public Task<long> NextNumberAsync(CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            _lastNumber++;
            return Task.FromResult(_lastNumber);
        }
    }

    public Task AddAsync(SubscriptionInvoice invoice, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(invoice);

        lock (_gate)
        {
            _invoices.Add(invoice);
        }

        return Task.CompletedTask;
    }

    public Task SaveAsync(SubscriptionInvoice invoice, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(invoice);
        lock (_gate)
        {
            var index = _invoices.FindIndex(existing => existing.Id == invoice.Id);
            if (index >= 0)
            {
                _invoices[index] = invoice;
            }
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<SubscriptionInvoice>> ListOverdueAsync(
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            IReadOnlyList<SubscriptionInvoice> result = _invoices
                .Where(invoice => invoice.IsOverdue(now))
                .ToArray();
            return Task.FromResult(result);
        }
    }

    public Task<SubscriptionInvoice?> FindAsync(
        string tenantCode,
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var code = Normalize(tenantCode);
        lock (_gate)
        {
            return Task.FromResult(_invoices.FirstOrDefault(invoice =>
                invoice.Id == id && string.Equals(invoice.TenantCode, code, StringComparison.Ordinal)));
        }
    }

    public Task<IReadOnlyList<SubscriptionInvoice>> ListAsync(
        string? tenantCode = null,
        CancellationToken cancellationToken = default)
    {
        var code = string.IsNullOrWhiteSpace(tenantCode) ? null : Normalize(tenantCode);
        lock (_gate)
        {
            IReadOnlyList<SubscriptionInvoice> result = _invoices
                .Where(invoice => code is null || string.Equals(invoice.TenantCode, code, StringComparison.Ordinal))
                .OrderByDescending(invoice => invoice.IssuedAt)
                .ThenByDescending(invoice => invoice.Number)
                .ToArray();
            return Task.FromResult(result);
        }
    }

    public Task<bool> ExistsForPeriodAsync(
        string tenantCode,
        DateOnly periodStart,
        CancellationToken cancellationToken = default)
    {
        var code = Normalize(tenantCode);
        lock (_gate)
        {
            return Task.FromResult(_invoices.Any(invoice =>
                invoice.PeriodStart == periodStart
                && string.Equals(invoice.TenantCode, code, StringComparison.Ordinal)));
        }
    }

    private static string Normalize(string tenantCode) =>
        (tenantCode ?? string.Empty).Trim().ToLowerInvariant();
}

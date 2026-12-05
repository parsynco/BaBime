using System.Collections.Concurrent;
using InsuHub.Application.Orders;
using InsuHub.Domain.Orders;

namespace InsuHub.Infrastructure.Orders;

/// <summary>
/// (PostgreSQL).
/// per tenant.
/// </summary>
public sealed class InMemoryOrderStore : IOrderStore
{
    private readonly ConcurrentDictionary<string, long> _sequences = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<(string TenantCode, string Id), Order> _orders = new();

    public Task<long> NextOrderNumberAsync(string tenantCode, CancellationToken cancellationToken = default)
    {
        var next = _sequences.AddOrUpdate(tenantCode, 1, static (_, current) => current + 1);
        return Task.FromResult(next);
    }

    public Task AddAsync(Order order, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(order);
        if (!_orders.TryAdd((order.TenantCode, order.Id), order))
        {
            throw new InvalidOperationException($"Order {order.Id} already exists.");
        }

        return Task.CompletedTask;
    }

    public Task SaveAsync(Order order, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(order);
        _orders[(order.TenantCode, order.Id)] = order;
        return Task.CompletedTask;
    }

    public Task<Order?> FindAsync(string tenantCode, string orderId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_orders.GetValueOrDefault((tenantCode, orderId)));

    public Task<Order?> FindByQuoteAsync(string tenantCode, Guid quoteId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_orders.Values.FirstOrDefault(o => o.TenantCode == tenantCode && o.QuoteId == quoteId));

    public Task<IReadOnlyList<Order>> ListForCustomerAsync(
        string tenantCode,
        Guid customerId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Order>>(
            _orders.Values
                .Where(o => o.TenantCode == tenantCode && o.CustomerId == customerId)
                .OrderByDescending(o => o.CreatedAt)
                .ToList());

    public Task<IReadOnlyList<Order>> ListForTenantAsync(
        string tenantCode,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Order>>(
            _orders.Values
                .Where(o => o.TenantCode == tenantCode)
                .OrderByDescending(o => o.UpdatedAt)
                .ToList());
}

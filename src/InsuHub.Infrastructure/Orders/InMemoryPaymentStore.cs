using System.Collections.Concurrent;
using InsuHub.Application.Orders;
using InsuHub.Domain.Orders;

namespace InsuHub.Infrastructure.Orders;

/// <summary> idempotency authority.</summary>
public sealed class InMemoryPaymentStore : IPaymentStore
{
    private readonly ConcurrentDictionary<(string TenantCode, Guid Id), Payment> _payments = new();
    private readonly ConcurrentDictionary<(string TenantCode, string Key), Payment> _byIdempotency = new();
    private readonly ConcurrentDictionary<string, Payment> _byAuthority = new(StringComparer.Ordinal);

    public Task AddAsync(Payment payment, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(payment);

        var key = (payment.TenantCode, payment.IdempotencyKey);
        // idempotency:.
        if (!_byIdempotency.TryAdd(key, payment))
        {
            throw new InvalidOperationException("Duplicate idempotency key.");
        }

        _payments[(payment.TenantCode, payment.Id)] = payment;
        if (payment.Authority is not null)
        {
            _byAuthority[payment.Authority] = payment;
        }

        return Task.CompletedTask;
    }

    public Task SaveAsync(Payment payment, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(payment);
        _payments[(payment.TenantCode, payment.Id)] = payment;
        if (payment.Authority is not null)
        {
            _byAuthority[payment.Authority] = payment;
        }

        return Task.CompletedTask;
    }

    public Task<Payment?> FindAsync(string tenantCode, Guid paymentId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_payments.GetValueOrDefault((tenantCode, paymentId)));

    public Task<Payment?> FindByAuthorityAsync(string authority, CancellationToken cancellationToken = default) =>
        Task.FromResult(authority is null ? null : _byAuthority.GetValueOrDefault(authority));

    public Task<Payment?> FindByIdempotencyKeyAsync(
        string tenantCode,
        string idempotencyKey,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(_byIdempotency.GetValueOrDefault((tenantCode, idempotencyKey)));

    public Task<IReadOnlyList<Payment>> ListForOrderAsync(
        string tenantCode,
        string orderId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Payment>>(
            _payments.Values
                .Where(p => p.TenantCode == tenantCode && p.OrderId == orderId)
                .OrderByDescending(p => p.CreatedAt)
                .ToList());

    public Task<IReadOnlyList<Payment>> ListPendingAsync(
        string tenantCode,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Payment>>(
            _payments.Values
                .Where(p => p.TenantCode == tenantCode && p.Status == PaymentStatus.Redirected)
                .OrderBy(p => p.CreatedAt)
                .ToList());

    public Task<IReadOnlyList<Payment>> ListForTenantAsync(
        string tenantCode,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Payment>>(
            _payments.Values
                .Where(p => p.TenantCode == tenantCode)
                .OrderByDescending(p => p.CreatedAt)
                .ToList());
}

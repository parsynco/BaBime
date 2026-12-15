using System.Collections.Concurrent;
using InsuHub.Application.Inquiries;
using InsuHub.Domain.Inquiries;

namespace InsuHub.Infrastructure.Inquiries;

/// <summary>
/// migration.
/// (tenantCode, inquiryId) tenant.
/// </summary>
public sealed class InMemoryInquiryStore : IInquiryStore
{
    private readonly ConcurrentDictionary<(string TenantCode, Guid Id), Inquiry> _items = new();

    public Task AddAsync(Inquiry inquiry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inquiry);
        _items[(inquiry.TenantCode, inquiry.Id)] = inquiry;
        return Task.CompletedTask;
    }

    public Task SaveAsync(Inquiry inquiry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inquiry);
        _items[(inquiry.TenantCode, inquiry.Id)] = inquiry;
        return Task.CompletedTask;
    }

    public Task<Inquiry?> FindAsync(string tenantCode, Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.TryGetValue((tenantCode, id), out var inquiry) ? inquiry : null);

    public Task<IReadOnlyList<Inquiry>> ListForCustomerAsync(
        string tenantCode,
        Guid customerId,
        int take = 20,
        CancellationToken cancellationToken = default)
    {
        IReadOnlyList<Inquiry> result = _items.Values
            .Where(i => string.Equals(i.TenantCode, tenantCode, StringComparison.Ordinal) && i.CustomerId == customerId)
            .OrderByDescending(i => i.CreatedAt)
            .Take(Math.Clamp(take, 1, 100))
            .ToArray();

        return Task.FromResult(result);
    }

    public Task<IReadOnlyList<Inquiry>> ListGuestForMobileAsync(
        string tenantCode,
        string mobile,
        CancellationToken cancellationToken = default)
    {
        var normalizedMobile = InsuHub.Domain.Inquiries.InquiryInput.Digits(mobile);
        IReadOnlyList<Inquiry> result = _items.Values
            .Where(i => string.Equals(i.TenantCode, tenantCode, StringComparison.Ordinal)
                && i.CustomerId == Guid.Empty
                && string.Equals(i.Input.Mobile, normalizedMobile, StringComparison.Ordinal))
            .OrderByDescending(i => i.CreatedAt)
            .ToArray();
        return Task.FromResult(result);
    }

    public Task<IReadOnlyList<Inquiry>> ListForTenantAsync(
        string tenantCode,
        CancellationToken cancellationToken = default)
    {
        IReadOnlyList<Inquiry> result = _items.Values
            .Where(i => string.Equals(i.TenantCode, tenantCode, StringComparison.Ordinal))
            .OrderByDescending(i => i.CreatedAt)
            .ToArray();

        return Task.FromResult(result);
    }
}

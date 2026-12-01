using Babimeh.Application.DiscountTransfers;
using Babimeh.Domain.DiscountTransfers;

namespace Babimeh.Infrastructure.DiscountTransfers;

/// <summary>
/// S8. FR-DT-011 ()
///.
/// </summary>
public sealed class InMemoryDiscountTransferStore : IDiscountTransferStore
{
    private readonly object _gate = new();
    private readonly List<DiscountTransferRequest> _requests = [];
    private readonly Dictionary<string, long> _sequences = new(StringComparer.Ordinal);

    public Task<long> NextRequestNumberAsync(string tenantCode, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            _sequences.TryGetValue(tenantCode, out var current);
            var next = current + 1;
            _sequences[tenantCode] = next;
            return Task.FromResult(4000 + next);
        }
    }

    public Task<bool> TryAddAsync(DiscountTransferRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        lock (_gate)
        {
            var hasActive = _requests.Any(existing =>
                string.Equals(existing.TenantCode, request.TenantCode, StringComparison.Ordinal)
                && string.Equals(
                    existing.TransferorNationalId,
                    request.TransferorNationalId,
                    StringComparison.Ordinal)
                && DiscountTransferRequest.IsActive(existing.Status));

            if (hasActive)
            {
                return Task.FromResult(false);
            }

            _requests.Add(request);
            return Task.FromResult(true);
        }
    }

    public Task<DiscountTransferRequest?> FindAsync(
        string tenantCode,
        Guid requestId,
        CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            return Task.FromResult(_requests.FirstOrDefault(request =>
                request.Id == requestId
                && string.Equals(request.TenantCode, tenantCode, StringComparison.Ordinal)));
        }
    }

    public Task<DiscountTransferRequest?> FindActiveAsync(
        string tenantCode,
        string transferorNationalId,
        CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            return Task.FromResult(_requests.FirstOrDefault(request =>
                string.Equals(request.TenantCode, tenantCode, StringComparison.Ordinal)
                && string.Equals(request.TransferorNationalId, transferorNationalId, StringComparison.Ordinal)
                && DiscountTransferRequest.IsActive(request.Status)));
        }
    }

    public Task<IReadOnlyList<DiscountTransferRequest>> ListForCustomerAsync(
        string tenantCode,
        Guid customerId,
        CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            IReadOnlyList<DiscountTransferRequest> result = _requests
                .Where(request =>
                    string.Equals(request.TenantCode, tenantCode, StringComparison.Ordinal)
                    && request.CustomerId == customerId)
                .OrderByDescending(request => request.CreatedAt)
                .ToArray();
            return Task.FromResult(result);
        }
    }

    public Task<IReadOnlyList<DiscountTransferRequest>> ListForTenantAsync(
        string tenantCode,
        CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            IReadOnlyList<DiscountTransferRequest> result = _requests
                .Where(request => string.Equals(request.TenantCode, tenantCode, StringComparison.Ordinal))
                .OrderByDescending(request => request.CreatedAt)
                .ToArray();
            return Task.FromResult(result);
        }
    }

    public Task<IReadOnlyList<DiscountTransferRequest>> ListOverdueAsync(
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            IReadOnlyList<DiscountTransferRequest> result = _requests
                .Where(request =>
                    request.Status is DiscountTransferStatus.PendingDocuments or DiscountTransferStatus.PendingReview
                    && request.ExpiresAt <= now)
                .ToArray();
            return Task.FromResult(result);
        }
    }

    public Task SaveAsync(DiscountTransferRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return Task.CompletedTask;
    }
}

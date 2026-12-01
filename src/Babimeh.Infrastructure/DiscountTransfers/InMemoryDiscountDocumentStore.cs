using Babimeh.Application.DiscountTransfers;
using Babimeh.Domain.DiscountTransfers;

namespace Babimeh.Infrastructure.DiscountTransfers;

/// <summary>
///.
/// () (FR-DT-007).
/// </summary>
public sealed class InMemoryDiscountDocumentStore : IDiscountDocumentStore
{
    private readonly object _gate = new();
    private readonly List<DiscountTransferDocument> _documents = [];

    public Task AddOrReplaceAsync(
        DiscountTransferDocument document,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);

        lock (_gate)
        {
            _documents.RemoveAll(existing =>
                existing.TenantCode == document.TenantCode
                && existing.RequestId == document.RequestId
                && existing.DocumentType == document.DocumentType);
            _documents.Add(document);
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<DiscountTransferDocument>> ListAsync(
        string tenantCode,
        Guid requestId,
        CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            IReadOnlyList<DiscountTransferDocument> result = _documents
                .Where(document =>
                    string.Equals(document.TenantCode, tenantCode, StringComparison.Ordinal)
                    && document.RequestId == requestId)
                .OrderBy(document => document.UploadedAt)
                .ToArray();
            return Task.FromResult(result);
        }
    }

    public Task<DiscountTransferDocument?> FindAsync(
        string tenantCode,
        Guid requestId,
        Guid documentId,
        CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            return Task.FromResult(_documents.FirstOrDefault(document =>
                document.Id == documentId
                && document.RequestId == requestId
                && string.Equals(document.TenantCode, tenantCode, StringComparison.Ordinal)));
        }
    }

    public Task<bool> DeleteAsync(
        string tenantCode,
        Guid requestId,
        Guid documentId,
        CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            var removed = _documents.RemoveAll(document =>
                document.Id == documentId
                && document.RequestId == requestId
                && string.Equals(document.TenantCode, tenantCode, StringComparison.Ordinal));
            return Task.FromResult(removed > 0);
        }
    }
}

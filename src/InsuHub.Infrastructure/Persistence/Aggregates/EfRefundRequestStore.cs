using InsuHub.Application.Billing;

namespace InsuHub.Infrastructure.Persistence.Aggregates;

public sealed class EfRefundRequestStore(IAggregateRepository repository) : IRefundRequestStore
{
    public async Task<RefundRequest?> FindAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var record = await repository.FindAnyTenantAsync(AggregateRecordTypes.RefundRequest, id, cancellationToken).ConfigureAwait(false);
        return record is null ? null : ToModel(record);
    }

    public async Task<RefundRequest?> FindByInvoiceAsync(string tenantCode, Guid invoiceId, CancellationToken cancellationToken = default)
    {
        var records = await repository.ListAsync(tenantCode, AggregateRecordTypes.RefundRequest, cancellationToken).ConfigureAwait(false);
        return records.Select(ToModel).FirstOrDefault(r => r.InvoiceId == invoiceId);
    }

    public async Task<IReadOnlyList<RefundRequest>> ListForTenantAsync(string tenantCode, CancellationToken cancellationToken = default)
    {
        var records = await repository.ListAsync(tenantCode, AggregateRecordTypes.RefundRequest, cancellationToken).ConfigureAwait(false);
        return records.Select(ToModel).OrderByDescending(r => r.CreatedAt).ToArray();
    }

    public Task IssueAsync(RefundRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var state = new RefundRequestState
        {
            Id = request.Id,
            TenantCode = request.TenantCode,
            InvoiceId = request.InvoiceId,
            Amount = request.Amount,
            Reason = request.Reason,
            Status = request.Status,
            CreatedAt = request.CreatedAt,
            CorrectiveInvoiceId = request.CorrectiveInvoiceId,
        };
        return repository.UpsertAsync(AggregateMappings.ToRecord(state), cancellationToken);
    }

    public async Task ApproveAsync(Guid id, Guid approverId, CancellationToken cancellationToken = default)
    {
        var record = await repository.FindAnyTenantAsync(AggregateRecordTypes.RefundRequest, id, cancellationToken).ConfigureAwait(false);
        if (record is null) return;
        var state = AggregateMappings.ToRefundRequestState(record);
        state.Status = "approved";
        state.ReviewedBy = approverId;
        state.ReviewedAt = DateTimeOffset.UtcNow;
        await repository.SaveAsync(AggregateMappings.ToRecord(state), cancellationToken).ConfigureAwait(false);
    }

    public async Task SetCorrectiveInvoiceAsync(Guid id, Guid correctiveInvoiceId, CancellationToken cancellationToken = default)
    {
        var record = await repository.FindAnyTenantAsync(AggregateRecordTypes.RefundRequest, id, cancellationToken).ConfigureAwait(false);
        if (record is null) return;
        var state = AggregateMappings.ToRefundRequestState(record);
        state.CorrectiveInvoiceId = correctiveInvoiceId;
        await repository.SaveAsync(AggregateMappings.ToRecord(state), cancellationToken).ConfigureAwait(false);
    }

    public async Task RejectAsync(Guid id, string reason, Guid adminId, CancellationToken cancellationToken = default)
    {
        var record = await repository.FindAnyTenantAsync(AggregateRecordTypes.RefundRequest, id, cancellationToken).ConfigureAwait(false);
        if (record is null) return;
        var state = AggregateMappings.ToRefundRequestState(record);
        state.Status = "rejected";
        state.ReviewedBy = adminId;
        state.ReviewNote = reason;
        state.ReviewedAt = DateTimeOffset.UtcNow;
        await repository.SaveAsync(AggregateMappings.ToRecord(state), cancellationToken).ConfigureAwait(false);
    }

    private static RefundRequest ToModel(AggregateRecord record)
    {
        var s = AggregateMappings.ToRefundRequestState(record);
        return new RefundRequest(
            s.Id,
            s.TenantCode,
            s.Reason,
            s.Status,
            s.InvoiceId,
            s.CorrectiveInvoiceId,
            s.Amount,
            s.CreatedAt,
            s.ReviewedAt,
            s.ReviewedBy?.ToString());
    }
}

public sealed class InMemoryRefundRequestStore : IRefundRequestStore
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, RefundRequest> _items = new();

    public Task<RefundRequest?> FindAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.TryGetValue(id, out var r) ? r : null);

    public Task<RefundRequest?> FindByInvoiceAsync(string tenantCode, Guid invoiceId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.Values.FirstOrDefault(r => r.TenantCode == tenantCode && r.InvoiceId == invoiceId));

    public Task<IReadOnlyList<RefundRequest>> ListForTenantAsync(string tenantCode, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<RefundRequest>>(_items.Values.Where(r => r.TenantCode == tenantCode).OrderByDescending(r => r.CreatedAt).ToArray());

    public Task IssueAsync(RefundRequest request, CancellationToken cancellationToken = default)
    {
        _items[request.Id] = request;
        return Task.CompletedTask;
    }

    public Task ApproveAsync(Guid id, Guid approverId, CancellationToken cancellationToken = default)
    {
        if (_items.TryGetValue(id, out var r))
        {
            _items[id] = r with { Status = "approved", ProcessedAt = DateTimeOffset.UtcNow, ProcessedBy = approverId.ToString() };
        }
        return Task.CompletedTask;
    }

    public Task SetCorrectiveInvoiceAsync(Guid id, Guid correctiveInvoiceId, CancellationToken cancellationToken = default)
    {
        if (_items.TryGetValue(id, out var r))
        {
            _items[id] = r with { CorrectiveInvoiceId = correctiveInvoiceId };
        }
        return Task.CompletedTask;
    }

    public Task RejectAsync(Guid id, string reason, Guid adminId, CancellationToken cancellationToken = default)
    {
        if (_items.TryGetValue(id, out var r))
        {
            _items[id] = r with { Status = "rejected", ProcessedAt = DateTimeOffset.UtcNow, ProcessedBy = adminId.ToString() };
        }
        return Task.CompletedTask;
    }
}

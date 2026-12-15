using InsuHub.Application.DiscountTransfers;
using InsuHub.Application.Inquiries;
using InsuHub.Application.Orders;
using InsuHub.Application.Policies;
using InsuHub.Application.Pricing;
using InsuHub.Domain.DiscountTransfers;
using InsuHub.Domain.Inquiries;
using InsuHub.Domain.Orders;
using InsuHub.Domain.Policies;
using InsuHub.Domain.Pricing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace InsuHub.Infrastructure.Persistence.Aggregates;

/// <summary>Durable inquiry store; replaces the in-memory singleton when a database is configured.</summary>
public sealed class EfInquiryStore(IAggregateRepository repository) : IInquiryStore
{
    public Task AddAsync(Inquiry inquiry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inquiry);
        return repository.InsertAsync(AggregateMappings.ToRecord(inquiry), cancellationToken);
    }

    public Task SaveAsync(Inquiry inquiry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inquiry);
        return repository.UpsertAsync(AggregateMappings.ToRecord(inquiry), cancellationToken);
    }

    public async Task<Inquiry?> FindAsync(string tenantCode, Guid id, CancellationToken cancellationToken = default)
    {
        var record = await repository
            .FindAsync(tenantCode, AggregateRecordTypes.Inquiry, id, cancellationToken)
            .ConfigureAwait(false);
        return record is null ? null : AggregateMappings.ToInquiry(record);
    }

    public async Task<IReadOnlyList<Inquiry>> ListForCustomerAsync(
        string tenantCode,
        Guid customerId,
        int take = 20,
        CancellationToken cancellationToken = default)
    {
        var records = await repository
            .ListByOwnerAsync(tenantCode, AggregateRecordTypes.Inquiry, customerId, cancellationToken)
            .ConfigureAwait(false);

        return records
            .Take(Math.Clamp(take, 1, 100))
            .Select(AggregateMappings.ToInquiry)
            .ToArray();
    }

    public async Task<IReadOnlyList<Inquiry>> ListGuestForMobileAsync(
        string tenantCode,
        string mobile,
        CancellationToken cancellationToken = default)
    {
        var normalizedMobile = InsuHub.Domain.Inquiries.InquiryInput.Digits(mobile);
        var records = await repository
            .ListAsync(tenantCode, AggregateRecordTypes.Inquiry, cancellationToken)
            .ConfigureAwait(false);
        return records
            .Select(AggregateMappings.ToInquiry)
            .Where(i => i.CustomerId == Guid.Empty && string.Equals(i.Input.Mobile, normalizedMobile, StringComparison.Ordinal))
            .OrderByDescending(i => i.CreatedAt)
            .ToArray();
    }

    public async Task<IReadOnlyList<Inquiry>> ListForTenantAsync(
        string tenantCode,
        CancellationToken cancellationToken = default)
    {
        var records = await repository
            .ListAsync(tenantCode, AggregateRecordTypes.Inquiry, cancellationToken)
            .ConfigureAwait(false);
        return records.Select(AggregateMappings.ToInquiry).ToArray();
    }
}

/// <summary>Durable quote store: one set per inquiry plus individually addressable quotes.</summary>
public sealed class EfQuoteStore(IAggregateRepository repository) : IQuoteStore
{
    public async Task SaveAsync(QuoteSet quoteSet, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(quoteSet);

        await repository
            .UpsertAsync(AggregateMappings.ToRecord(quoteSet), cancellationToken)
            .ConfigureAwait(false);

        foreach (var quote in quoteSet.Quotes)
        {
            await repository
                .UpsertAsync(AggregateMappings.ToRecord(quote), cancellationToken)
                .ConfigureAwait(false);
        }
    }

    public Task SaveAsync(Quote quote, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(quote);
        return repository.UpsertAsync(AggregateMappings.ToRecord(quote), cancellationToken);
    }

    public async Task<QuoteSet?> FindLatestAsync(
        string tenantCode,
        Guid inquiryId,
        CancellationToken cancellationToken = default)
    {
        var setRecord = await repository
            .FindAsync(tenantCode, AggregateRecordTypes.QuoteSet, inquiryId, cancellationToken)
            .ConfigureAwait(false);
        if (setRecord is null)
        {
            return null;
        }

        var quoteRecords = await repository
            .ListByParentAsync(tenantCode, AggregateRecordTypes.Quote, inquiryId, cancellationToken)
            .ConfigureAwait(false);
        return AggregateMappings.ToQuoteSet(
            setRecord,
            quoteRecords.Select(AggregateMappings.ToQuote).ToArray());
    }

    public async Task<Quote?> FindAsync(string tenantCode, Guid quoteId, CancellationToken cancellationToken = default)
    {
        var record = await repository
            .FindAsync(tenantCode, AggregateRecordTypes.Quote, quoteId, cancellationToken)
            .ConfigureAwait(false);
        return record is null ? null : AggregateMappings.ToQuote(record);
    }

    public async Task<IReadOnlyList<QuoteSet>> ListForTenantAsync(
        string tenantCode,
        CancellationToken cancellationToken = default)
    {
        var sets = await repository
            .ListAsync(tenantCode, AggregateRecordTypes.QuoteSet, cancellationToken)
            .ConfigureAwait(false);

        var result = new List<QuoteSet>(sets.Count);
        foreach (var set in sets)
        {
            var quoteRecords = await repository
                .ListByParentAsync(tenantCode, AggregateRecordTypes.Quote, set.RecordId, cancellationToken)
                .ConfigureAwait(false);
            result.Add(AggregateMappings.ToQuoteSet(
                set,
                quoteRecords.Select(AggregateMappings.ToQuote).ToArray()));
        }

        return result;
    }
}

/// <summary>Durable order store with DB-allocated order numbers.</summary>
public sealed class EfOrderStore(IAggregateRepository repository) : IOrderStore
{
    public Task<long> NextOrderNumberAsync(string tenantCode, CancellationToken cancellationToken = default) =>
        repository.NextSequenceAsync(tenantCode, "order", cancellationToken);

    public Task AddAsync(Order order, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(order);
        return repository.InsertAsync(AggregateMappings.ToRecord(order), cancellationToken);
    }

    public Task SaveAsync(Order order, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(order);
        return repository.UpsertAsync(AggregateMappings.ToRecord(order), cancellationToken);
    }

    public async Task<Order?> FindAsync(string tenantCode, string orderId, CancellationToken cancellationToken = default)
    {
        var record = await repository
            .FindAsync(tenantCode, AggregateRecordTypes.Order, AggregateMappings.StableId(orderId), cancellationToken)
            .ConfigureAwait(false);
        return record is null ? null : AggregateMappings.ToOrder(record);
    }

    public async Task<Order?> FindByQuoteAsync(
        string tenantCode,
        Guid quoteId,
        CancellationToken cancellationToken = default)
    {
        var records = await repository
            .ListByParentAsync(tenantCode, AggregateRecordTypes.Order, quoteId, cancellationToken)
            .ConfigureAwait(false);
        return records.Count == 0 ? null : AggregateMappings.ToOrder(records[0]);
    }

    public async Task<IReadOnlyList<Order>> ListForCustomerAsync(
        string tenantCode,
        Guid customerId,
        CancellationToken cancellationToken = default)
    {
        var records = await repository
            .ListByOwnerAsync(tenantCode, AggregateRecordTypes.Order, customerId, cancellationToken)
            .ConfigureAwait(false);
        return records.Select(AggregateMappings.ToOrder).ToArray();
    }

    public async Task<IReadOnlyList<Order>> ListForTenantAsync(
        string tenantCode,
        CancellationToken cancellationToken = default)
    {
        var records = await repository
            .ListAsync(tenantCode, AggregateRecordTypes.Order, cancellationToken)
            .ConfigureAwait(false);
        return records
            .Select(AggregateMappings.ToOrder)
            .OrderByDescending(order => order.UpdatedAt)
            .ToArray();
    }
}

/// <summary>Durable payment store with idempotency and gateway-authority lookups.</summary>
public sealed class EfPaymentStore(IAggregateRepository repository) : IPaymentStore
{
    public Task AddAsync(Payment payment, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(payment);
        return repository.InsertAsync(AggregateMappings.ToRecord(payment), cancellationToken);
    }

    public Task SaveAsync(Payment payment, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(payment);
        return repository.UpsertAsync(AggregateMappings.ToRecord(payment), cancellationToken);
    }

    public async Task<Payment?> FindAsync(
        string tenantCode,
        Guid paymentId,
        CancellationToken cancellationToken = default)
    {
        var record = await repository
            .FindAsync(tenantCode, AggregateRecordTypes.Payment, paymentId, cancellationToken)
            .ConfigureAwait(false);
        return record is null ? null : AggregateMappings.ToPayment(record);
    }

    public async Task<Payment?> FindByAuthorityAsync(
        string authority,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(authority);

        // Gateway authorities are unique across tenants, so the callback can find its tenant here.
        var match = await repository
            .FindByLookupKeyAnyTenantAsync(AggregateRecordTypes.Payment, authority, cancellationToken)
            .ConfigureAwait(false);
        return match is null ? null : AggregateMappings.ToPayment(match);
    }

    public async Task<Payment?> FindByIdempotencyKeyAsync(
        string tenantCode,
        string idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        var record = await repository
            .FindByNaturalKeyAsync(tenantCode, AggregateRecordTypes.Payment, null, idempotencyKey, cancellationToken)
            .ConfigureAwait(false);
        return record is null ? null : AggregateMappings.ToPayment(record);
    }

    public async Task<IReadOnlyList<Payment>> ListForOrderAsync(
        string tenantCode,
        string orderId,
        CancellationToken cancellationToken = default)
    {
        var records = await repository
            .ListByParentAsync(tenantCode, AggregateRecordTypes.Payment, AggregateMappings.StableId(orderId), cancellationToken)
            .ConfigureAwait(false);
        return records.Select(AggregateMappings.ToPayment).ToArray();
    }

    public async Task<IReadOnlyList<Payment>> ListPendingAsync(
        string tenantCode,
        CancellationToken cancellationToken = default)
    {
        var records = await repository
            .ListByStatusesAsync(tenantCode, AggregateRecordTypes.Payment, [nameof(PaymentStatus.Redirected)], cancellationToken)
            .ConfigureAwait(false);
        return records.Select(AggregateMappings.ToPayment).ToArray();
    }

    public async Task<IReadOnlyList<Payment>> ListForTenantAsync(
        string tenantCode,
        CancellationToken cancellationToken = default)
    {
        var records = await repository
            .ListAsync(tenantCode, AggregateRecordTypes.Payment, cancellationToken)
            .ConfigureAwait(false);
        return records.Select(AggregateMappings.ToPayment).ToArray();
    }
}

/// <summary>Durable policy store with database-enforced number uniqueness.</summary>
public sealed class EfPolicyStore(IAggregateRepository repository) : IPolicyStore
{
    public async Task AddAsync(Policy policy, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(policy);

        var inserted = await repository
            .TryInsertAsync(AggregateMappings.ToRecord(policy), cancellationToken)
            .ConfigureAwait(false);

        if (!inserted)
        {
            throw new InvalidOperationException("Duplicate policy number for this insurer.");
        }
    }

    public Task SaveAsync(Policy policy, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(policy);
        return repository.UpsertAsync(AggregateMappings.ToRecord(policy), cancellationToken);
    }

    public async Task<Policy?> FindAsync(
        string tenantCode,
        Guid policyId,
        CancellationToken cancellationToken = default)
    {
        var record = await repository
            .FindAsync(tenantCode, AggregateRecordTypes.Policy, policyId, cancellationToken)
            .ConfigureAwait(false);
        return record is null ? null : AggregateMappings.ToPolicy(record);
    }

    public async Task<Policy?> FindByOrderAsync(
        string tenantCode,
        string orderId,
        CancellationToken cancellationToken = default)
    {
        var records = await repository
            .ListByParentAsync(tenantCode, AggregateRecordTypes.Policy, AggregateMappings.StableId(orderId), cancellationToken)
            .ConfigureAwait(false);
        return records.Count == 0 ? null : AggregateMappings.ToPolicy(records[0]);
    }

    public async Task<IReadOnlyList<Policy>> ListForCustomerAsync(
        string tenantCode,
        Guid customerId,
        CancellationToken cancellationToken = default)
    {
        var records = await repository
            .ListByOwnerAsync(tenantCode, AggregateRecordTypes.Policy, customerId, cancellationToken)
            .ConfigureAwait(false);
        return records
            .Select(AggregateMappings.ToPolicy)
            .OrderByDescending(policy => policy.IssuedAt)
            .ToArray();
    }

    public async Task<IReadOnlyList<Policy>> ListForTenantAsync(
        string tenantCode,
        DateOnly? fromDate,
        DateOnly? toDate,
        CancellationToken cancellationToken = default)
    {
        var records = await repository
            .ListAsync(tenantCode, AggregateRecordTypes.Policy, cancellationToken)
            .ConfigureAwait(false);
        return records
            .Select(AggregateMappings.ToPolicy)
            .Where(policy => fromDate is null || DateOnly.FromDateTime(policy.IssuedAt.UtcDateTime) >= fromDate)
            .Where(policy => toDate is null || DateOnly.FromDateTime(policy.IssuedAt.UtcDateTime) <= toDate)
            .OrderByDescending(policy => policy.IssuedAt)
            .ToArray();
    }

    public async Task<Policy?> FindByNumberAsync(
        string tenantCode,
        string companyCode,
        string policyNumber,
        CancellationToken cancellationToken = default)
    {
        var record = await repository
            .FindByNaturalKeyAsync(tenantCode, AggregateRecordTypes.Policy, companyCode, policyNumber, cancellationToken)
            .ConfigureAwait(false);
        return record is null ? null : AggregateMappings.ToPolicy(record);
    }
}

/// <summary>Durable discount-transfer store.</summary>
public sealed class EfDiscountTransferStore(IAggregateRepository repository) : IDiscountTransferStore
{
    private static readonly string[] ActiveStatuses =
    [
        nameof(DiscountTransferStatus.PendingDocuments),
        nameof(DiscountTransferStatus.PendingReview),
        nameof(DiscountTransferStatus.Approved),
    ];

    public async Task<long> NextRequestNumberAsync(
        string tenantCode,
        CancellationToken cancellationToken = default)
    {
        var next = await repository
            .NextSequenceAsync(tenantCode, "discount_transfer", cancellationToken)
            .ConfigureAwait(false);
        return 4000 + next;
    }

    public async Task<bool> TryAddAsync(
        DiscountTransferRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var active = await repository
            .ListByStatusesAsync(
                request.TenantCode,
                AggregateRecordTypes.DiscountTransfer,
                ActiveStatuses,
                cancellationToken)
            .ConfigureAwait(false);

        if (active.Any(record =>
            AggregateMappings.ToDiscountTransfer(record).TransferorNationalId == request.TransferorNationalId))
        {
            return false;
        }

        return await repository
            .TryInsertAsync(AggregateMappings.ToRecord(request), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<DiscountTransferRequest?> FindAsync(
        string tenantCode,
        Guid requestId,
        CancellationToken cancellationToken = default)
    {
        var record = await repository
            .FindAsync(tenantCode, AggregateRecordTypes.DiscountTransfer, requestId, cancellationToken)
            .ConfigureAwait(false);
        return record is null ? null : AggregateMappings.ToDiscountTransfer(record);
    }

    public async Task<DiscountTransferRequest?> FindActiveAsync(
        string tenantCode,
        string transferorNationalId,
        CancellationToken cancellationToken = default)
    {
        var records = await repository
            .ListByStatusesAsync(tenantCode, AggregateRecordTypes.DiscountTransfer, ActiveStatuses, cancellationToken)
            .ConfigureAwait(false);

        return records
            .Select(AggregateMappings.ToDiscountTransfer)
            .FirstOrDefault(request => request.TransferorNationalId == transferorNationalId);
    }

    public async Task<IReadOnlyList<DiscountTransferRequest>> ListForCustomerAsync(
        string tenantCode,
        Guid customerId,
        CancellationToken cancellationToken = default)
    {
        var records = await repository
            .ListByOwnerAsync(tenantCode, AggregateRecordTypes.DiscountTransfer, customerId, cancellationToken)
            .ConfigureAwait(false);
        return records.Select(AggregateMappings.ToDiscountTransfer).ToArray();
    }

    public async Task<IReadOnlyList<DiscountTransferRequest>> ListForTenantAsync(
        string tenantCode,
        CancellationToken cancellationToken = default)
    {
        var records = await repository
            .ListAsync(tenantCode, AggregateRecordTypes.DiscountTransfer, cancellationToken)
            .ConfigureAwait(false);
        return records.Select(AggregateMappings.ToDiscountTransfer).ToArray();
    }

    public async Task<IReadOnlyList<DiscountTransferRequest>> ListOverdueAsync(
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        var records = await repository
            .ListAllTenantsAsync(
                AggregateRecordTypes.DiscountTransfer,
                ActiveStatuses,
                DateTimeOffset.MaxValue,
                cancellationToken)
            .ConfigureAwait(false);

        return records
            .Select(AggregateMappings.ToDiscountTransfer)
            .Where(request =>
                request.Status is DiscountTransferStatus.PendingDocuments or DiscountTransferStatus.PendingReview
                && request.ExpiresAt <= now)
            .ToArray();
    }

    public Task SaveAsync(DiscountTransferRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return repository.UpsertAsync(AggregateMappings.ToRecord(request), cancellationToken);
    }
}

/// <summary>Durable discount document metadata store.</summary>
public sealed class EfDiscountDocumentStore(IAggregateRepository repository) : IDiscountDocumentStore
{
    public async Task AddOrReplaceAsync(
        DiscountTransferDocument document,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);

        var existing = await repository
            .ListByParentAsync(document.TenantCode, AggregateRecordTypes.DiscountDocument, document.RequestId, cancellationToken)
            .ConfigureAwait(false);

        foreach (var record in existing.Where(record => record.Scope == document.DocumentType))
        {
            await repository
                .DeleteAsync(record.TenantCode, record.RecordType, record.RecordId, cancellationToken)
                .ConfigureAwait(false);
        }

        await repository
            .InsertAsync(AggregateMappings.ToRecord(document), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task SaveAsync(DiscountTransferDocument document, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        await repository
            .UpsertAsync(AggregateMappings.ToRecord(document), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<DiscountTransferDocument>> ListAsync(
        string tenantCode,
        Guid requestId,
        CancellationToken cancellationToken = default)
    {
        var records = await repository
            .ListByParentAsync(tenantCode, AggregateRecordTypes.DiscountDocument, requestId, cancellationToken)
            .ConfigureAwait(false);
        return records.Select(AggregateMappings.ToDiscountDocument).ToArray();
    }

    public async Task<DiscountTransferDocument?> FindAsync(
        string tenantCode,
        Guid requestId,
        Guid documentId,
        CancellationToken cancellationToken = default)
    {
        var record = await repository
            .FindAsync(tenantCode, AggregateRecordTypes.DiscountDocument, documentId, cancellationToken)
            .ConfigureAwait(false);
        return record is null || record.ParentId != requestId
            ? null
            : AggregateMappings.ToDiscountDocument(record);
    }

    public async Task<bool> DeleteAsync(
        string tenantCode,
        Guid requestId,
        Guid documentId,
        CancellationToken cancellationToken = default)
    {
        var record = await repository
            .FindAsync(tenantCode, AggregateRecordTypes.DiscountDocument, documentId, cancellationToken)
            .ConfigureAwait(false);
        if (record is null || record.ParentId != requestId)
        {
            return false;
        }

        await repository
            .DeleteAsync(tenantCode, AggregateRecordTypes.DiscountDocument, documentId, cancellationToken)
            .ConfigureAwait(false);
        return true;
    }
}

/// <summary>Durable policy PDF store: bytes on disk, metadata in the database.</summary>
public sealed class FileSystemPolicyDocumentStore(
    IAggregateRepository repository,
    IPolicyDocumentStorage storage) : IPolicyDocumentStore
{
    public async Task SaveAsync(Guid policyId, PolicyDocument document, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);

        var policy = await repository
            .FindAnyTenantAsync(AggregateRecordTypes.Policy, policyId, cancellationToken)
            .ConfigureAwait(false)
            ?? throw new InvalidOperationException("Policy must be persisted before its document.");

        var storageKey = await storage
            .WriteAsync(policy.TenantCode, policyId, document, cancellationToken)
            .ConfigureAwait(false);

        await repository
            .UpsertAsync(
                AggregateMappings.ToRecord(policyId, policy.TenantCode, document, storageKey),
                cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<PolicyDocument?> GetAsync(Guid policyId, CancellationToken cancellationToken = default)
    {
        var metadata = await FindMetadataAsync(policyId, cancellationToken).ConfigureAwait(false);
        if (metadata is null)
        {
            return null;
        }

        var state = AggregateMappings.ToPolicyDocumentState(metadata);
        var content = await storage.ReadAsync(state.StorageKey, cancellationToken).ConfigureAwait(false);
        return content is null ? null : new PolicyDocument(content, state.ContentType, state.FileName);
    }

    private Task<AggregateRecord?> FindMetadataAsync(Guid policyId, CancellationToken cancellationToken) =>
        repository.FindAnyTenantAsync(AggregateRecordTypes.PolicyDocument, policyId, cancellationToken);
}

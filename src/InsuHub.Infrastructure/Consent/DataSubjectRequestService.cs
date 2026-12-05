using InsuHub.Application.Auditing;
using InsuHub.Application.Consent;
using InsuHub.Infrastructure.Persistence;
using InsuHub.Infrastructure.Persistence.Aggregates;

namespace InsuHub.Infrastructure.Consent;

public sealed class DataSubjectRequestService(
    IAggregateRepository repository,
    IAuditLog audit,
    TimeProvider timeProvider) : IDataSubjectRequestService
{
    public async Task<DataSubjectRequest> RequestAccessAsync(
        string tenantCode, Guid customerId, string? reason, CancellationToken cancellationToken = default)
    {
        return await CreateAsync(tenantCode, customerId, DataSubjectRequestKinds.Access, reason, cancellationToken).ConfigureAwait(false);
    }

    public async Task<DataSubjectRequest> RequestDeletionAsync(
        string tenantCode, Guid customerId, string? reason, CancellationToken cancellationToken = default)
    {
        return await CreateAsync(tenantCode, customerId, DataSubjectRequestKinds.Deletion, reason, cancellationToken).ConfigureAwait(false);
    }

    private async Task<DataSubjectRequest> CreateAsync(
        string tenantCode, Guid customerId, string kind, string? reason, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var state = new DataSubjectRequestState
        {
            Id = Guid.NewGuid(),
            TenantCode = tenantCode,
            CustomerId = customerId,
            Kind = kind,
            Status = DataSubjectRequestStatuses.Pending,
            Reason = reason,
            CreatedAt = now,
        };
        await repository.InsertAsync(AggregateMappings.ToRecord(state), cancellationToken).ConfigureAwait(false);

        await audit.RecordAsync(new AuditEntry(
            $"data_subject.{kind}_requested",
            $"درخواست {kind} داده برای مشتری {customerId} ثبت شد.",
            TenantCode: tenantCode,
            ActorId: customerId,
            EntityType: "data_subject_request",
            EntityId: state.Id.ToString()), cancellationToken).ConfigureAwait(false);

        return ToModel(state);
    }

    public async Task<IReadOnlyList<DataSubjectRequest>> ListForCustomerAsync(
        string tenantCode, Guid customerId, CancellationToken cancellationToken = default)
    {
        var records = await repository.ListAsync(tenantCode, AggregateRecordTypes.DataSubjectRequest, cancellationToken).ConfigureAwait(false);
        return records.Select(AggregateMappings.ToDataSubjectRequestState)
            .Where(s => s.CustomerId == customerId)
            .Select(ToModel)
            .OrderByDescending(r => r.CreatedAt)
            .ToArray();
    }

    public async Task<IReadOnlyList<DataSubjectRequest>> ListForTenantAsync(
        string tenantCode, CancellationToken cancellationToken = default)
    {
        var records = await repository.ListAsync(tenantCode, AggregateRecordTypes.DataSubjectRequest, cancellationToken).ConfigureAwait(false);
        return records.Select(AggregateMappings.ToDataSubjectRequestState)
            .Select(ToModel)
            .OrderByDescending(r => r.CreatedAt)
            .ToArray();
    }

    public async Task<DataSubjectRequest?> ProcessAsync(
        Guid id, string action, Guid adminId, string? note, CancellationToken cancellationToken = default)
    {
        var record = await repository.FindAnyTenantAsync(AggregateRecordTypes.DataSubjectRequest, id, cancellationToken).ConfigureAwait(false);
        if (record is null) return null;
        var state = AggregateMappings.ToDataSubjectRequestState(record);
        var normalized = (action ?? string.Empty).Trim().ToLowerInvariant();
        state.Status = normalized == "approve"
            ? DataSubjectRequestStatuses.Approved
            : normalized == "reject"
                ? DataSubjectRequestStatuses.Rejected
                : state.Status;
        if (state.Status is DataSubjectRequestStatuses.Approved or DataSubjectRequestStatuses.Rejected)
        {
            state.ProcessedAt = timeProvider.GetUtcNow();
            state.ProcessedBy = adminId.ToString();
            state.ReviewNote = note;
        }
        await repository.SaveAsync(AggregateMappings.ToRecord(state), cancellationToken).ConfigureAwait(false);

        await audit.RecordAsync(new AuditEntry(
            $"data_subject.{state.Kind}_{state.Status}",
            $"درخواست {state.Kind} داده {id} {state.Status} شد.",
            TenantCode: state.TenantCode,
            ActorId: adminId,
            EntityType: "data_subject_request",
            EntityId: id.ToString()), cancellationToken).ConfigureAwait(false);

        return ToModel(state);
    }

    private static DataSubjectRequest ToModel(DataSubjectRequestState s) => new(
        s.Id, s.TenantCode, s.CustomerId, s.Kind, s.Status, s.Reason, s.ReviewNote, s.CreatedAt, s.ProcessedAt, s.ProcessedBy);
}

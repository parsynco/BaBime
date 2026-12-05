using InsuHub.Application.Auditing;
using InsuHub.Domain.Inquiries;

namespace InsuHub.Application.Inquiries;

public sealed class InquiryService(
    IInquiryStore store,
    IInquiryExecutionDispatcher queue,
    IAuditLog audit,
    IInquiryRateLimiter rateLimiter,
    TimeProvider timeProvider) : IInquiryService
{
    public async Task<StartInquiryResult> StartAsync(StartInquiryCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var errors = InquiryInputValidator.Validate(command.Input);
        if (errors.Count > 0)
        {
            return StartInquiryResult.Invalid(errors);
        }

        if (!rateLimiter.TryAcquire(command.Input.OwnerNationalId))
        {
            return StartInquiryResult.RateLimited();
        }

        var inquiry = new Inquiry(
            Guid.NewGuid(),
            command.TenantCode,
            command.CustomerId,
            command.Input,
            timeProvider.GetUtcNow());

        await store.AddAsync(inquiry, cancellationToken);
        await audit.RecordAsync(
            new AuditEntry(
                "inquiry.started",
                $"استعلام جدید برای پلاک {inquiry.Input.Plate} ثبت شد.",
                TenantCode: inquiry.TenantCode,
                ActorId: inquiry.CustomerId,
                EntityType: "inquiry",
                EntityId: inquiry.Id.ToString()),
            cancellationToken);

        await queue.EnqueueAsync(new InquiryExecutionItem(inquiry.TenantCode, inquiry.Id), cancellationToken);
        return StartInquiryResult.Ok(inquiry);
    }

    public async Task<InquiryQueryResult> GetAsync(
        string tenantCode,
        Guid customerId,
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var inquiry = await store.FindAsync(tenantCode, id, cancellationToken);
        return inquiry is null || inquiry.CustomerId != customerId
            ? InquiryQueryResult.Missing()
            : InquiryQueryResult.Found(inquiry);
    }

    public Task<IReadOnlyList<Inquiry>> ListAsync(string tenantCode, Guid customerId, CancellationToken cancellationToken = default) =>
        store.ListForCustomerAsync(tenantCode, customerId, cancellationToken: cancellationToken);

    public async Task<InquiryQueryResult> GetGuestAsync(string tenantCode, Guid id, CancellationToken cancellationToken = default)
    {
        var inquiry = await store.FindAsync(tenantCode, id, cancellationToken);
        return inquiry is null || inquiry.CustomerId != Guid.Empty
            ? InquiryQueryResult.Missing()
            : InquiryQueryResult.Found(inquiry);
    }
}

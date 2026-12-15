namespace InsuHub.Application.Billing;

public sealed record RefundRequest(
    Guid Id,
    string TenantCode,
    string Reason,
    string Status, // "pending", "approved", "rejected"
    Guid InvoiceId,
    Guid? CorrectiveInvoiceId,
    long Amount,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ProcessedAt,
    string? ProcessedBy);

public interface IRefundRequestStore
{
    Task<RefundRequest?> FindAsync(Guid id, CancellationToken cancellationToken = default);
    Task<RefundRequest?> FindByInvoiceAsync(string tenantCode, Guid invoiceId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<RefundRequest>> ListForTenantAsync(string tenantCode, CancellationToken cancellationToken = default);
    Task IssueAsync(RefundRequest request, CancellationToken cancellationToken = default);
    Task ApproveAsync(Guid id, Guid approverId, CancellationToken cancellationToken = default);
    Task SetCorrectiveInvoiceAsync(Guid id, Guid correctiveInvoiceId, CancellationToken cancellationToken = default);
    Task RejectAsync(Guid id, string reason, Guid adminId, CancellationToken cancellationToken = default);
}

public interface IRefundRequestService
{
    Task<RefundRequest> RequestRefundAsync(
        string tenantCode,
        Guid invoiceId,
        string reason,
        Guid requesterId,
        CancellationToken cancellationToken = default);

    Task<RefundRequest> ApproveAsync(Guid id, Guid approverId, CancellationToken cancellationToken = default);

    Task<RefundRequest> RejectAsync(Guid id, string reason, Guid adminId, CancellationToken cancellationToken = default);
}

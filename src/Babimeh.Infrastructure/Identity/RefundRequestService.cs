using Babimeh.Application.Auditing;
using Babimeh.Application.Billing;

namespace Babimeh.Infrastructure.Identity;

public sealed class EfRefundRequestService(
    IRefundRequestStore store,
    IInvoiceService invoices,
    IAuditLog audit,
    TimeProvider timeProvider) : IRefundRequestService
{
    public async Task<RefundRequest> RequestRefundAsync(
        string tenantCode,
        Guid invoiceId,
        string reason,
        Guid requesterId,
        CancellationToken cancellationToken = default)
    {
        var invoice = await invoices.GetAsync(tenantCode, invoiceId, cancellationToken).ConfigureAwait(false);
        if (invoice is null)
        {
            throw new ArgumentException("Invoice not found", nameof(invoiceId));
        }

        var request = new RefundRequest(
            Guid.NewGuid(),
            tenantCode,
            reason,
            "pending",
            invoiceId,
            null,
            invoice.TotalAmount,
            timeProvider.GetUtcNow(),
            null,
            null);

        await store.IssueAsync(request, cancellationToken).ConfigureAwait(false);
        await audit.RecordAsync(
            new AuditEntry(
                "billing.refund_requested",
                $"درخواست بازپرداخت برای صورت‌حساب {invoice.InvoiceNo} ثبت شد. مبلغ: {invoice.TotalAmount} ریال",
                TenantCode: tenantCode,
                ActorId: requesterId,
                EntityType: "refund_request",
                EntityId: request.Id.ToString()),
            cancellationToken).ConfigureAwait(false);

        return request;
    }

    public async Task<RefundRequest> ApproveAsync(Guid id, Guid approverId, CancellationToken cancellationToken = default)
    {
        await store.ApproveAsync(id, approverId, cancellationToken).ConfigureAwait(false);

        await audit.RecordAsync(
            new AuditEntry(
                "billing.refund_approved",
                $"بازپرداخت درخواست {id} تأیید شد.",
                TenantCode: null,
                ActorId: approverId,
                EntityType: "refund_request",
                EntityId: id.ToString()),
            cancellationToken).ConfigureAwait(false);

        return await store.FindAsync(id, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("Refund request not found.");
    }

    public async Task<RefundRequest> RejectAsync(Guid id, string reason, Guid adminId, CancellationToken cancellationToken = default)
    {
        await store.RejectAsync(id, reason, adminId, cancellationToken).ConfigureAwait(false);

        await audit.RecordAsync(
            new AuditEntry(
                "billing.refund_rejected",
                $"بازپرداخت درخواست {id} رد شد: {reason}",
                TenantCode: null,
                ActorId: adminId,
                EntityType: "refund_request",
                EntityId: id.ToString()),
            cancellationToken).ConfigureAwait(false);

        return await store.FindAsync(id, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("Refund request not found.");
    }
}

public sealed class InMemoryRefundRequestService(
    IRefundRequestStore store,
    IInvoiceService invoices,
    TimeProvider timeProvider) : IRefundRequestService
{
    public async Task<RefundRequest> RequestRefundAsync(
        string tenantCode,
        Guid invoiceId,
        string reason,
        Guid requesterId,
        CancellationToken cancellationToken = default)
    {
        var invoice = await invoices.GetAsync(tenantCode, invoiceId, cancellationToken).ConfigureAwait(false);
        var amount = invoice?.TotalAmount ?? 0;

        var request = new RefundRequest(
            Guid.NewGuid(),
            tenantCode,
            reason,
            "pending",
            invoiceId,
            null,
            amount,
            timeProvider.GetUtcNow(),
            null,
            null);

        await store.IssueAsync(request, cancellationToken).ConfigureAwait(false);
        return request;
    }

    public async Task<RefundRequest> ApproveAsync(Guid id, Guid approverId, CancellationToken cancellationToken = default)
    {
        await store.ApproveAsync(id, approverId, cancellationToken).ConfigureAwait(false);
        return await store.FindAsync(id, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("Refund request not found.");
    }

    public async Task<RefundRequest> RejectAsync(Guid id, string reason, Guid adminId, CancellationToken cancellationToken = default)
    {
        await store.RejectAsync(id, reason, adminId, cancellationToken).ConfigureAwait(false);
        return await store.FindAsync(id, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("Refund request not found.");
    }
}

using InsuHub.Application.Auditing;
using InsuHub.Application.Billing;

namespace InsuHub.Infrastructure.Identity;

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

        // FR-BIZ-019: only a paid invoice can be refunded, and only once at a time.
        if (invoice.Status != InsuHub.Domain.Billing.SubscriptionInvoiceStatus.Paid)
        {
            throw new ArgumentException("Only a paid invoice can be refunded.", nameof(invoiceId));
        }

        var existing = await store.FindByInvoiceAsync(tenantCode, invoiceId, cancellationToken).ConfigureAwait(false);
        if (existing is { Status: "pending" })
        {
            throw new ArgumentException("A pending refund request already exists for this invoice.", nameof(invoiceId));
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
        var current = await store.FindAsync(id, cancellationToken).ConfigureAwait(false);
        if (current is null)
        {
            throw new InvalidOperationException("Refund request not found.");
        }

        if (!string.Equals(current.Status, "pending", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Only a pending refund request can be approved.");
        }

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
        var current = await store.FindAsync(id, cancellationToken).ConfigureAwait(false);
        if (current is null)
        {
            throw new InvalidOperationException("Refund request not found.");
        }

        if (!string.Equals(current.Status, "pending", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Only a pending refund request can be rejected.");
        }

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
        if (invoice is null)
        {
            throw new ArgumentException("Invoice not found", nameof(invoiceId));
        }

        if (invoice.Status != InsuHub.Domain.Billing.SubscriptionInvoiceStatus.Paid)
        {
            throw new ArgumentException("Only a paid invoice can be refunded.", nameof(invoiceId));
        }

        var existing = await store.FindByInvoiceAsync(tenantCode, invoiceId, cancellationToken).ConfigureAwait(false);
        if (existing is { Status: "pending" })
        {
            throw new ArgumentException("A pending refund request already exists for this invoice.", nameof(invoiceId));
        }

        var amount = invoice.TotalAmount;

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
        var current = await store.FindAsync(id, cancellationToken).ConfigureAwait(false);
        if (current is null)
        {
            throw new InvalidOperationException("Refund request not found.");
        }

        if (!string.Equals(current.Status, "pending", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Only a pending refund request can be approved.");
        }

        await store.ApproveAsync(id, approverId, cancellationToken).ConfigureAwait(false);
        return await store.FindAsync(id, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("Refund request not found.");
    }

    public async Task<RefundRequest> RejectAsync(Guid id, string reason, Guid adminId, CancellationToken cancellationToken = default)
    {
        var current = await store.FindAsync(id, cancellationToken).ConfigureAwait(false);
        if (current is null)
        {
            throw new InvalidOperationException("Refund request not found.");
        }

        if (!string.Equals(current.Status, "pending", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Only a pending refund request can be rejected.");
        }

        await store.RejectAsync(id, reason, adminId, cancellationToken).ConfigureAwait(false);
        return await store.FindAsync(id, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("Refund request not found.");
    }
}

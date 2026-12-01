using Babimeh.Application.Auditing;
using Babimeh.Application.Experts;
using Babimeh.Application.Inquiries;
using Babimeh.Application.Orders;
using Babimeh.Application.Policies;
using Babimeh.Domain.Inquiries;
using Babimeh.Domain.Orders;
using Babimeh.Domain.Policies;
using Microsoft.Extensions.Logging;

namespace Babimeh.Infrastructure.Experts;

/// <summary>
/// (S7): pending_review/pending_documents
/// / / (FR-EXP-001..006/012).
/// </summary>
public sealed partial class ExpertQueueService(
    IOrderStore orders,
    IInquiryStore inquiries,
    IPolicyStore policies,
    IIssuanceService issuance,
    IPaymentService payments,
    ExpertQueueOptions options,
    IAuditLog audit,
    ICaseNoteStore caseNotes,
    TimeProvider timeProvider,
    ILogger<ExpertQueueService> logger) : IExpertQueueService
{

    private static readonly TimeSpan IranOffset = TimeSpan.FromMinutes(210);

    public async Task<ExpertQueueView> ListAsync(
        string tenantCode,
        ExpertQueueQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantCode);
        query ??= new ExpertQueueQuery(null, null);

        var now = timeProvider.GetUtcNow();
        var all = await orders.ListForTenantAsync(tenantCode, cancellationToken);

        var records = new List<(ExpertQueueItem Item, string NationalId, string Phone)>(all.Count);
        foreach (var order in all)
        {
            var inquiry = await inquiries.FindAsync(tenantCode, order.InquiryId, cancellationToken);
            var policy = order.Status == OrderStatus.Issued
                ? await policies.FindByOrderAsync(tenantCode, order.Id, cancellationToken)
                : null;
            records.Add((
                Map(order, inquiry, policy, now, options.Sla),
                Digits(inquiry?.Input.OwnerNationalId ?? string.Empty),
                Digits(inquiry?.Input.Mobile ?? string.Empty)));
        }

        var summary = new ExpertQueueSummary(
            records.Count(r => r.Item.Status == StatusSlug(OrderStatus.PendingReview)),
            records.Count(r => r.Item.Status == StatusSlug(OrderStatus.PendingDocuments)),
            records.Count(r =>
                r.Item.Status == StatusSlug(OrderStatus.Issued) &&
                IsToday(r.Item.PaidAt ?? r.Item.CreatedAt, now)),
            records.Count(r => r.Item.Overdue));

        var status = string.IsNullOrWhiteSpace(query.Status) ? null : query.Status.Trim().ToLowerInvariant();
        var filtered = records.AsEnumerable();
        if (status is not null and not "all")
        {
            filtered = filtered.Where(r => r.Item.Status == status);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim();
            var digits = Digits(term);
            var plate = InquiryInput.NormalizePlate(term);
            filtered = filtered.Where(r =>
                r.Item.OrderNo.ToString(System.Globalization.CultureInfo.InvariantCulture).Contains(term, StringComparison.Ordinal)
                || (plate.Length >= 4 && r.Item.VehiclePlate is { Length: > 0 } itemPlate
                    && itemPlate.Contains(plate, StringComparison.Ordinal))
                || (digits.Length >= 4 && (r.NationalId.Contains(digits, StringComparison.Ordinal)
                    || r.Phone.Contains(digits, StringComparison.Ordinal)))
                || (r.Item.PolicyNumber is { Length: > 0 } policyNumber
                    && policyNumber.Contains(term, StringComparison.OrdinalIgnoreCase)));
        }

        var take = Math.Clamp(query.Take, 1, 200);
        return new ExpertQueueView(summary, filtered.Take(take).Select(r => r.Item).ToList());
    }

    public async Task<ExpertCaseDetail?> GetAsync(
        string tenantCode,
        Guid orderId,
        CancellationToken cancellationToken = default)
    {
        var order = await orders.FindAsync(tenantCode, orderId, cancellationToken);
        if (order is null)
        {
            return null;
        }

        var now = timeProvider.GetUtcNow();
        var inquiry = await inquiries.FindAsync(tenantCode, order.InquiryId, cancellationToken);
        var policy = await policies.FindByOrderAsync(tenantCode, order.Id, cancellationToken);

        var services = inquiry?.Services
            .OrderBy(s => s.Kind)
            .Select(s => new ExpertCaseService(
                s.Kind.ToString().ToLowerInvariant(),
                s.State.ToString().ToLowerInvariant(),
                s.ErrorCode))
            .ToList() ?? [];

        var events = order.Events
            .Select(e => new ExpertCaseEvent(
                e.Type,
                e.From is { } from ? StatusSlug(from) : null,
                StatusSlug(e.To),
                e.At,
                e.ActorType))
            .ToList();

        var notes = await caseNotes.ListForOrderAsync(tenantCode, orderId, cancellationToken);

        return new ExpertCaseDetail(
            Map(order, inquiry, policy, now, options.Sla),
            Mask(inquiry?.Input.Mobile, 4, 2),
            inquiry?.Decision?.Outcome.ToString().ToLowerInvariant(),
            inquiry?.CompletedAt,
            services,
            events,
            order.ReviewNote,
            order.AssignedExpertId?.ToString(),
            order.AssignedAt,
            order.Status == OrderStatus.PendingReview,
            ExpertReasonCodes.All,
            notes);
    }

    public async Task<ExpertActionResult> AssignAsync(
        ExpertActionContext context,
        CancellationToken cancellationToken = default)
    {
        var (order, error) = await LoadAsync(context, cancellationToken);
        if (error is not null)
        {
            return error;
        }

        if (order!.Status is not (OrderStatus.PendingReview or OrderStatus.PendingDocuments))
        {
            return StateInvalid(order.Status);
        }

        order.AssignTo(context.StaffUserId, context.StaffName, timeProvider.GetUtcNow());
        await orders.SaveAsync(order, cancellationToken);
        await RecordAsync(context, "expert.case_assigned", $"پرونده {order.OrderNo} به {context.StaffName} تخصیص یافت.", cancellationToken);
        return ExpertActionResult.Ok(version: order.Version);
    }

    public async Task<ExpertActionResult> ApproveAsync(
        ExpertActionContext context,
        string? policyNumber,
        string? trackingCode,
        string? note,
        CancellationToken cancellationToken = default)
    {
        var (order, error) = await LoadAsync(context, cancellationToken);
        if (error is not null)
        {
            return error;
        }

        if (order!.Status != OrderStatus.PendingReview)
        {
            return StateInvalid(order.Status);
        }

        var result = string.IsNullOrWhiteSpace(policyNumber)
            ? await issuance.IssueViaAdapterAsync(
                context.TenantCode, order.Id, context.StaffUserId, context.StaffName, cancellationToken)
            : await issuance.IssueManuallyAsync(
                context.TenantCode,
                order.Id,
                policyNumber.Trim(),
                trackingCode,
                context.StaffUserId,
                context.StaffName,
                cancellationToken);

        if (result.Outcome == IssuanceOutcome.AlreadyIssued && result.Policy is { } existing)
        {
            return ExpertActionResult.Ok(existing.PolicyNumber, order.Version);
        }

        if (!result.Issued || result.Policy is null)
        {
            return ExpertActionResult.Fail(
                result.ReasonCode ?? "ISSUANCE_FAILED",
                result.Reason ?? "صدور بیمه‌نامه انجام نشد.");
        }

        var summary = string.IsNullOrWhiteSpace(note)
            ? $"پرونده {order.OrderNo} توسط {context.StaffName} تأیید و بیمه‌نامه {result.Policy.PolicyNumber} صادر شد."
            : $"پرونده {order.OrderNo} توسط {context.StaffName} تأیید شد: {note}";
        await RecordAsync(context, "expert.case_approved", summary, cancellationToken);

        LogApproved(logger, order.OrderNo, result.Policy.PolicyNumber, context.StaffName);
        return ExpertActionResult.Ok(result.Policy.PolicyNumber, order.Version);
    }

    public async Task<ExpertActionResult> RejectAsync(
        ExpertActionContext context,
        string reasonCode,
        string? note,
        CancellationToken cancellationToken = default)
    {
        if (!ExpertReasonCodes.IsKnown(reasonCode))
        {
            return ExpertActionResult.Fail("REASON_CODE_INVALID", "دلیل رد پرونده معتبر نیست.");
        }

        var (order, error) = await LoadAsync(context, cancellationToken);
        if (error is not null)
        {
            return error;
        }

        if (order!.Status is not (OrderStatus.PendingReview or OrderStatus.PendingDocuments))
        {
            return StateInvalid(order.Status);
        }

        var now = timeProvider.GetUtcNow();

        // FR-PAY-004:.
        // ().
        var refund = await payments.RefundOrderPaymentAsync(
            context.TenantCode,
            order.Id,
            $"رد پرونده {order.OrderNo} ({reasonCode})",
            context.StaffUserId,
            cancellationToken);

        if (!refund.Succeeded)
        {
            LogRefundFailure(logger, order.OrderNo, refund.ErrorCode);
            return ExpertActionResult.Fail(
                refund.ErrorCode ?? "PAYMENT_REFUND_FAILED",
                refund.ErrorMessage ?? "بازگشت وجه انجام نشد؛ پرونده رد نشد.");
        }

        order.Reject(now, reasonCode, note);
        await orders.SaveAsync(order, cancellationToken);
        var refundNote = refund.Payment is null
            ? string.Empty
            : $" وجه پرداخت‌شده بازگشت داده شد (مرجع {refund.Payment.RefundReferenceId}).";

        await RecordAsync(
            context,
            "expert.case_rejected",
            $"پرونده {order.OrderNo} توسط {context.StaffName} رد شد ({reasonCode}).{refundNote}",
            cancellationToken);

        LogRejected(logger, order.OrderNo, reasonCode, context.StaffName);
        return ExpertActionResult.Ok(version: order.Version);
    }

    public async Task<ExpertActionResult> RequestDocumentsAsync(
        ExpertActionContext context,
        string reasonCode,
        string? note,
        CancellationToken cancellationToken = default)
    {
        if (!ExpertReasonCodes.IsKnown(reasonCode))
        {
            return ExpertActionResult.Fail("REASON_CODE_INVALID", "دلیل درخواست مدرک معتبر نیست.");
        }

        var (order, error) = await LoadAsync(context, cancellationToken);
        if (error is not null)
        {
            return error;
        }

        if (order!.Status != OrderStatus.PendingReview)
        {
            return StateInvalid(order.Status);
        }

        var now = timeProvider.GetUtcNow();
        order.RequestDocuments(now, reasonCode, note);
        await orders.SaveAsync(order, cancellationToken);
        await RecordAsync(
            context,
            "expert.documents_requested",
            $"از پرونده {order.OrderNo} مدرک بیشتری خواسته شد ({reasonCode}).",
            cancellationToken);

        return ExpertActionResult.Ok(version: order.Version);
    }

    public async Task<ExpertActionResult> EscalateAsync(
        ExpertActionContext context,
        string? note,
        CancellationToken cancellationToken = default)
    {
        var (order, error) = await LoadAsync(context, cancellationToken);
        if (error is not null)
        {
            return error;
        }

        if (order!.Status is not (OrderStatus.PendingReview or OrderStatus.PendingDocuments))
        {
            return StateInvalid(order.Status);
        }

        order.Escalate(timeProvider.GetUtcNow());
        await orders.SaveAsync(order, cancellationToken);
        await RecordAsync(
            context,
            "expert.case_escalated",
            $"پرونده {order.OrderNo} برای بررسی مدیر ارجاع شد. {note}".Trim(),
            cancellationToken);

        return ExpertActionResult.Ok(version: order.Version);
    }

    public async Task<ExpertActionResult> AddNoteAsync(
        ExpertActionContext context,
        string body,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(body);
        var (order, error) = await LoadAsync(context, cancellationToken);
        if (error is not null)
        {
            return error;
        }

        var now = timeProvider.GetUtcNow();
        var note = new CaseNote(Guid.NewGuid(), order!.Id, context.StaffUserId, context.StaffName, body.Trim(), now);
        await caseNotes.AddAsync(note, context.TenantCode, cancellationToken);
        await RecordAsync(context, "expert.note_added", $"یادداشت داخلی روی پرونده {order.OrderNo} ثبت شد.", cancellationToken);
        return ExpertActionResult.Ok(version: order.Version);
    }

    private async Task<(Order? Order, ExpertActionResult? Error)> LoadAsync(
        ExpertActionContext context,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        var order = await orders.FindAsync(context.TenantCode, context.OrderId, cancellationToken);
        if (order is null)
        {
            return (null, ExpertActionResult.Fail("ORDER_NOT_FOUND", "پرونده یافت نشد."));
        }

        if (order.Version != context.ExpectedVersion)
        {
            return (null, ExpertActionResult.Fail(
                "ORDER_VERSION_CONFLICT",
                "این پرونده هم‌زمان توسط کارشناس دیگری تغییر کرده است؛ فهرست را دوباره بارگذاری کنید."));
        }

        return (order, null);
    }

    private Task RecordAsync(
        ExpertActionContext context,
        string action,
        string summary,
        CancellationToken cancellationToken) =>
        audit.RecordAsync(
            new AuditEntry(
                action,
                summary,
                TenantCode: context.TenantCode,
                ActorId: context.StaffUserId,
                EntityType: "order",
                EntityId: context.OrderId.ToString()),
            cancellationToken);

    private static ExpertActionResult StateInvalid(OrderStatus status) =>
        ExpertActionResult.Fail(
            "ORDER_STATE_INVALID",
            $"اقدام در وضعیت {StatusSlug(status)} مجاز نیست.");

    private static ExpertQueueItem Map(Order order, Inquiry? inquiry, Policy? policy, DateTimeOffset now, TimeSpan sla)
    {
        var waitingMinutes = order.Status is OrderStatus.PendingReview or OrderStatus.PendingDocuments
            ? Math.Max(0, (int)(now - (order.PaidAt ?? order.CreatedAt)).TotalMinutes)
            : 0;

        return new ExpertQueueItem(
            order.Id,
            order.OrderNo,
            StatusSlug(order.Status),
            order.CompanyCode,
            order.CompanyName,
            order.TotalAmount,
            inquiry?.Input.Plate,
            string.IsNullOrEmpty(inquiry?.Input.Plate) ? null : InquiryInput.FormatPlate(inquiry.Input.Plate),
            Mask(inquiry?.Input.OwnerNationalId, 3, 2),
            order.ReviewReasonCode,
            order.RejectionReasonCode,
            order.AssignedExpertName,
            policy?.PolicyNumber,
            order.CreatedAt,
            order.PaidAt,
            waitingMinutes,
            order.Version,
            waitingMinutes > sla.TotalMinutes && order.Status is OrderStatus.PendingReview or OrderStatus.PendingDocuments);
    }

    private static bool IsToday(DateTimeOffset at, DateTimeOffset now) =>
        (at + IranOffset).Date == (now + IranOffset).Date;

    private static string StatusSlug(OrderStatus status) => status switch
    {
        OrderStatus.PendingReview => "pending_review",
        OrderStatus.PendingDocuments => "pending_documents",
        OrderStatus.PendingPayment => "pending_payment",
        OrderStatus.Issued => "issued",
        _ => status.ToString().ToLowerInvariant(),
    };

    private static string? Mask(string? value, int keepStart, int keepEnd)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var digits = Digits(value);
        if (digits.Length <= keepStart + keepEnd)
        {
            return new string('*', digits.Length);
        }

        return digits[..keepStart] + "*****" + digits[^keepEnd..];
    }

    private static string Digits(string value) =>
        new(value.Where(char.IsAsciiDigit).ToArray());

    [LoggerMessage(EventId = 5030, Level = LogLevel.Information,
        Message = "Order {OrderNo} approved by {StaffName}; policy {PolicyNumber} issued.")]
    private static partial void LogApproved(ILogger logger, long orderNo, string policyNumber, string staffName);

    [LoggerMessage(EventId = 5031, Level = LogLevel.Information,
        Message = "Order {OrderNo} rejected by {StaffName} ({ReasonCode}).")]
    private static partial void LogRejected(ILogger logger, long orderNo, string reasonCode, string staffName);

    [LoggerMessage(EventId = 5032, Level = LogLevel.Warning,
        Message = "Refund before rejecting order {OrderNo} failed ({ErrorCode}); order stays in review.")]
    private static partial void LogRefundFailure(ILogger logger, long orderNo, string? errorCode);
}

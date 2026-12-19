using InsuHub.Application.Auditing;
using InsuHub.Application.Experts;
using InsuHub.Application.Inquiries;
using InsuHub.Application.Notifications;
using InsuHub.Application.Orders;
using InsuHub.Application.Tenancy;
using InsuHub.Application.Policies;
using InsuHub.Domain.Inquiries;
using InsuHub.Domain.Orders;
using InsuHub.Domain.Policies;
using Microsoft.Extensions.Logging;

namespace InsuHub.Infrastructure.Experts;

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
    IOrderWorkflowService workflow,
    ISupportPoolService pools,
    IOrderCommentService comments,
    IInAppNotificationService inAppNotifications,
    ICustomerNotificationService customerNotifications,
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
            var policy = order.StatusCode == "issued"
                ? await policies.FindByOrderAsync(tenantCode, order.Id, cancellationToken)
                : null;
            records.Add((
                Map(order, inquiry, policy, now, options.Sla),
                Digits(inquiry?.Input.OwnerNationalId ?? string.Empty),
                Digits(inquiry?.Input.Mobile ?? string.Empty)));
        }

        var summary = new ExpertQueueSummary(
            records.Count(r => r.Item.Status == "pending_review"),
            records.Count(r => r.Item.Status == "pending_documents"),
            records.Count(r =>
                r.Item.Status == "issued" &&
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

    public async Task<ExpertQueueView> ListForTenantsAsync(
        IReadOnlyList<string> tenantCodes,
        ExpertQueueQuery query,
        CancellationToken cancellationToken = default)
    {
        query ??= new ExpertQueueQuery(null, null);
        if (tenantCodes is null || tenantCodes.Count == 0)
        {
            return new ExpertQueueView(new ExpertQueueSummary(0, 0, 0, 0), []);
        }

        var mergedItems = new List<ExpertQueueItem>();
        int pending = 0, docs = 0, issuedToday = 0, overdue = 0;
        var now = timeProvider.GetUtcNow();
        foreach (var code in tenantCodes.Distinct(StringComparer.Ordinal))
        {
            var view = await ListAsync(code, query, cancellationToken).ConfigureAwait(false);
            mergedItems.AddRange(view.Items);
            pending += view.Summary.PendingReview;
            docs += view.Summary.PendingDocuments;
            issuedToday += view.Summary.IssuedToday;
            overdue += view.Summary.Overdue;
        }

        var take = Math.Clamp(query.Take, 1, 200);
        return new ExpertQueueView(
            new ExpertQueueSummary(pending, docs, issuedToday, overdue),
            mergedItems.Take(take).ToList());
    }

    public async Task<ExpertCaseDetail?> GetAsync(
        string tenantCode,
        string orderId,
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
                e.From,
                e.To,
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
            order.StatusCode == "pending_review",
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

        if (order!.StatusCode is not ("pending_review" or "pending_documents"))
        {
            return StateInvalid(order.StatusCode);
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

        if (order!.StatusCode != "pending_review")
        {
            return StateInvalid(order.StatusCode);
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

        try
        {
            await customerNotifications.NotifyAsync(
                new CustomerNotification(
                    order.TenantCode,
                    order.CustomerId,
                    "بیمه‌نامه صادر شد",
                    $"بیمه‌نامه سفارش {order.OrderNo} صادر شد (شماره {result.Policy.PolicyNumber}).",
                    EmailSubject: $"صدور بیمه‌نامه سفارش {order.OrderNo}"),
                cancellationToken);
        }
        catch { }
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

        if (order!.StatusCode is not ("pending_review" or "pending_documents"))
        {
            return StateInvalid(order.StatusCode);
        }

        var now = timeProvider.GetUtcNow();

        // FR-PAY-004:.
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

        if (order!.StatusCode != "pending_review")
        {
            return StateInvalid(order.StatusCode);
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

        if (order!.StatusCode is not ("pending_review" or "pending_documents"))
        {
            return StateInvalid(order.StatusCode);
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

    public async Task<ExpertActionResult> ReturnToSupportAsync(
        ExpertActionContext context,
        string reasonCode,
        string? note,
        CancellationToken cancellationToken = default)
    {
        if (!ExpertReasonCodes.IsKnown(reasonCode))
            return ExpertActionResult.Fail("REASON_CODE_INVALID", "دلیل برگشت معتبر نیست.");

        var (order, error) = await LoadAsync(context, cancellationToken);
        if (error is not null) return error;

        var _tr = await workflow.TransitionAsync(order!, "returned_to_support", new WorkflowTransitionContext(context.TenantCode, order!.Id, context.StaffUserId, context.StaffName, reasonCode, note), cancellationToken);
        if (!_tr.Success) return ExpertActionResult.Fail(_tr.Error ?? "TRANSITION_FAILED", "برگشت به پشتیبان مجاز نیست.");

        // auto-assign least-loaded support from pool
        var assignee = await pools.PickAssigneeAsync(context.TenantCode, order.Type, cancellationToken);
        if (assignee.HasValue)
            order.SetAssignedSupportId(assignee.Value);

        if (!string.IsNullOrWhiteSpace(note))
            await comments.AddNoteAsync(context.TenantCode, order.Id, context.StaffUserId, context.StaffName, note!, cancellationToken);

        await orders.SaveAsync(order, cancellationToken);
        await RecordAsync(context, "expert.returned_to_support", $"پرونده {order.OrderNo} به پشتیبان برگشت داده شد ({reasonCode}).", cancellationToken);

        // notify assigned support (best-effort)
        if (assignee.HasValue)
        {
            try { await inAppNotifications.PublishAsync(context.TenantCode, assignee.Value, NotificationOwnerTypes.Staff, "پرونده به شما ارجاع شد", $"پرونده {order.OrderNo} برای بررسی به شما ارجاع شد.", $"/issuer/support", cancellationToken); }
            catch { }
        }
        return ExpertActionResult.Ok(version: order.Version);
    }

    public async Task<ExpertActionResult> ReturnToSellerAsync(
        ExpertActionContext context,
        string reasonCode,
        string? note,
        CancellationToken cancellationToken = default)
    {
        if (!ExpertReasonCodes.IsKnown(reasonCode))
            return ExpertActionResult.Fail("REASON_CODE_INVALID", "دلیل برگشت معتبر نیست.");

        var (order, error) = await LoadAsync(context, cancellationToken);
        if (error is not null) return error;

        var _tr = await workflow.TransitionAsync(order!, "returned_to_seller", new WorkflowTransitionContext(context.TenantCode, order!.Id, context.StaffUserId, context.StaffName, reasonCode, note), cancellationToken);
        if (!_tr.Success) return ExpertActionResult.Fail(_tr.Error ?? "TRANSITION_FAILED", "برگشت به فروشنده مجاز نیست.");

        if (!string.IsNullOrWhiteSpace(note))
            await comments.AddNoteAsync(context.TenantCode, order.Id, context.StaffUserId, context.StaffName, note!, cancellationToken);

        await orders.SaveAsync(order, cancellationToken);
        await RecordAsync(context, "expert.returned_to_seller", $"پرونده {order.OrderNo} به فروشنده برگشت داده شد ({reasonCode}).", cancellationToken);

        if (order.SellerId.HasValue)
        {
            try { await inAppNotifications.PublishAsync(context.TenantCode, order.SellerId.Value, NotificationOwnerTypes.Staff, "پرونده به شما برگشت داده شد", $"پرونده {order.OrderNo} برای اصلاح به شما برگشت داده شد.", $"/tenantpanel/orders", cancellationToken); }
            catch { }
        }
        return ExpertActionResult.Ok(version: order.Version);
    }

    public async Task<ExpertActionResult> ResolveReturnAsync(
        ExpertActionContext context,
        string? note,
        CancellationToken cancellationToken = default)
    {
        var (order, error) = await LoadAsync(context, cancellationToken);
        if (error is not null) return error;

        var _tr = await workflow.TransitionAsync(order!, "in_review", new WorkflowTransitionContext(context.TenantCode, order!.Id, context.StaffUserId, context.StaffName, null, note), cancellationToken);
        if (!_tr.Success) return ExpertActionResult.Fail(_tr.Error ?? "TRANSITION_FAILED", "حل برگشت مجاز نیست.");

        if (!string.IsNullOrWhiteSpace(note))
            await comments.AddNoteAsync(context.TenantCode, order.Id, context.StaffUserId, context.StaffName, note!, cancellationToken);

        await orders.SaveAsync(order, cancellationToken);
        await RecordAsync(context, "expert.return_resolved", $"پرونده {order.OrderNo} مجدداً در حال بررسی قرار گرفت.", cancellationToken);

        if (order.IssuerId.HasValue)
        {
            try { await inAppNotifications.PublishAsync(context.TenantCode, order.IssuerId.Value, NotificationOwnerTypes.Staff, "پرونده مجدداً در حال بررسی", $"پرونده {order.OrderNo} مجدداً در حال بررسی قرار گرفت.", $"/issuer", cancellationToken); }
            catch { }
        }
        return ExpertActionResult.Ok(version: order.Version);
    }

    public async Task<ExpertActionResult> ForwardToSellerAsync(
        ExpertActionContext context,
        string reasonCode,
        string? note,
        CancellationToken cancellationToken = default)
    {
        if (!ExpertReasonCodes.IsKnown(reasonCode))
            return ExpertActionResult.Fail("REASON_CODE_INVALID", "دلیل فوروارد معتبر نیست.");

        var (order, error) = await LoadAsync(context, cancellationToken);
        if (error is not null) return error;

        var _tr = await workflow.TransitionAsync(order!, "returned_to_seller", new WorkflowTransitionContext(context.TenantCode, order!.Id, context.StaffUserId, context.StaffName, reasonCode, note), cancellationToken);
        if (!_tr.Success) return ExpertActionResult.Fail(_tr.Error ?? "TRANSITION_FAILED", "فوروارد به فروشنده مجاز نیست.");

        if (!string.IsNullOrWhiteSpace(note))
            await comments.AddNoteAsync(context.TenantCode, order.Id, context.StaffUserId, context.StaffName, note!, cancellationToken);

        await orders.SaveAsync(order, cancellationToken);
        await RecordAsync(context, "expert.forwarded_to_seller", $"پرونده {order.OrderNo} به فروشنده فوروارد شد ({reasonCode}).", cancellationToken);

        if (order.SellerId.HasValue)
        {
            try { await inAppNotifications.PublishAsync(context.TenantCode, order.SellerId.Value, NotificationOwnerTypes.Staff, "پرونده به شما فوروارد شد", $"پرونده {order.OrderNo} برای اقدام به شما فوروارد شد.", $"/tenantpanel/orders", cancellationToken); }
            catch { }
        }
        return ExpertActionResult.Ok(version: order.Version);
    }

    public async Task<ExpertActionResult> ForwardToSupportAsync(
        ExpertActionContext context,
        string reasonCode,
        string? note,
        CancellationToken cancellationToken = default)
    {
        if (!ExpertReasonCodes.IsKnown(reasonCode))
            return ExpertActionResult.Fail("REASON_CODE_INVALID", "دلیل فوروارد معتبر نیست.");

        var (order, error) = await LoadAsync(context, cancellationToken);
        if (error is not null) return error;

        var _tr = await workflow.TransitionAsync(order!, "returned_to_support", new WorkflowTransitionContext(context.TenantCode, order!.Id, context.StaffUserId, context.StaffName, reasonCode, note), cancellationToken);
        if (!_tr.Success) return ExpertActionResult.Fail(_tr.Error ?? "TRANSITION_FAILED", "فوروارد به پشتیبان مجاز نیست.");

        // auto-assign support from pool
        var assignee = await pools.PickAssigneeAsync(context.TenantCode, order.Type, cancellationToken);
        if (assignee.HasValue)
            order.SetAssignedSupportId(assignee.Value);

        if (!string.IsNullOrWhiteSpace(note))
            await comments.AddNoteAsync(context.TenantCode, order.Id, context.StaffUserId, context.StaffName, note!, cancellationToken);

        await orders.SaveAsync(order, cancellationToken);
        await RecordAsync(context, "expert.forwarded_to_support", $"پرونده {order.OrderNo} به پشتیبان فوروارد شد ({reasonCode}).", cancellationToken);

        if (assignee.HasValue)
        {
            try { await inAppNotifications.PublishAsync(context.TenantCode, assignee.Value, NotificationOwnerTypes.Staff, "پرونده به شما فوروارد شد", $"پرونده {order.OrderNo} برای بررسی به شما فوروارد شد.", $"/issuer/support", cancellationToken); }
            catch { }
        }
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

    private static ExpertActionResult StateInvalid(string status) =>
        ExpertActionResult.Fail(
            "ORDER_STATE_INVALID",
            $"اقدام در وضعیت {status} مجاز نیست.");

    private static ExpertQueueItem Map(Order order, Inquiry? inquiry, Policy? policy, DateTimeOffset now, TimeSpan sla)
    {
        var waitingMinutes = order.StatusCode is "pending_review" or "pending_documents"
            ? Math.Max(0, (int)(now - (order.PaidAt ?? order.CreatedAt)).TotalMinutes)
            : 0;

        return new ExpertQueueItem(
            order.Id,
            order.OrderNo,
            order.StatusCode,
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
            waitingMinutes > sla.TotalMinutes && order.StatusCode is "pending_review" or "pending_documents");
    }

    private static bool IsToday(DateTimeOffset at, DateTimeOffset now) =>
        (at + IranOffset).Date == (now + IranOffset).Date;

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

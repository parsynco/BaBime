using Babimeh.Application.Auditing;
using Babimeh.Application.DiscountTransfers;
using Babimeh.Domain.DiscountTransfers;
using Babimeh.Domain.Inquiries;
using Microsoft.Extensions.Logging;

namespace Babimeh.Infrastructure.DiscountTransfers;

/// <summary>
/// Discount transfer expert queue and actions (S9). tenant-scoped
/// expectedVersion
///. audit.
/// </summary>
public sealed class DiscountTransferReviewService(
    IDiscountTransferStore store,
    IDiscountDocumentStore documents,
    DiscountTransferOptions options,
    TimeProvider timeProvider,
    IAuditLog audit,
    IDiscountTransferNotifier notifier,
    ILogger<DiscountTransferReviewService> logger) : IDiscountTransferReviewService
{
    public async Task<DiscountReviewListView> ListAsync(
        string tenantCode,
        DiscountReviewQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var all = await store.ListForTenantAsync(tenantCode, cancellationToken).ConfigureAwait(false);
        var now = timeProvider.GetUtcNow();
        var today = now.UtcDateTime.Date;

        var summary = new DiscountReviewSummary(
            all.Count(request => request.Status == DiscountTransferStatus.PendingReview),
            all.Count(request => request.Status == DiscountTransferStatus.PendingDocuments),
            all.Count(request => request.ApprovedAt is { } approved && approved.UtcDateTime.Date == today),
            all.Count(request => request.Status == DiscountTransferStatus.Expired));

        var status = ParseStatus(query.Status);
        IEnumerable<DiscountTransferRequest> filtered = all;
        if (status is { } wanted)
        {
            filtered = filtered.Where(request => request.Status == wanted);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            var digits = InquiryInput.Digits(search);
            var plate = InquiryInput.NormalizePlate(search);
            filtered = filtered.Where(request =>
                (digits.Length >= 4 && (
                    request.TransferorNationalId.Contains(digits, StringComparison.Ordinal)
                    || request.ReceiverNationalId.Contains(digits, StringComparison.Ordinal)
                    || request.RequestNo.ToString(System.Globalization.CultureInfo.InvariantCulture).Contains(digits, StringComparison.Ordinal)))
                || (plate.Length >= 4 && (
                    request.SourceVehiclePlate.Contains(plate, StringComparison.Ordinal)
                    || request.TargetVehiclePlate.Contains(plate, StringComparison.Ordinal))));
        }

        var take = Math.Clamp(query.Take, 1, 200);
        var selected = filtered.Take(take).ToArray();
        var items = new List<DiscountReviewItem>(selected.Length);
        foreach (var request in selected)
        {
            var requestDocuments = await documents.ListAsync(tenantCode, request.Id, cancellationToken)
                .ConfigureAwait(false);
            items.Add(MapItem(request, requestDocuments));
        }

        return new DiscountReviewListView(summary, items);
    }

    public async Task<DiscountReviewDetail?> GetAsync(
        string tenantCode,
        Guid requestId,
        CancellationToken cancellationToken = default)
    {
        var request = await store.FindAsync(tenantCode, requestId, cancellationToken).ConfigureAwait(false);
        if (request is null)
        {
            return null;
        }

        var requestDocuments = await documents.ListAsync(tenantCode, requestId, cancellationToken)
            .ConfigureAwait(false);

        return new DiscountReviewDetail(
            MapItem(request, requestDocuments),
            request.Relationship.ToString().ToLowerInvariant(),
            request.RelationshipVerified,
            request.VerificationMethod.ToString().ToLowerInvariant(),
            request.RuleSetCode,
            request.RuleSetVersion,
            request.Checks,
            request.RequiredDocuments,
            request.RejectionReason,
            request.ReviewNote,
            request.ReviewerName,
            request.ReviewedAt,
            requestDocuments.Select(MapDocument).ToArray(),
            request.Events,
            DiscountReviewReasonCodes.All);
    }

    public async Task<DiscountReviewActionResult> ApproveAsync(
        DiscountReviewActionContext context,
        string? note,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var loaded = await LoadForActionAsync(context, cancellationToken).ConfigureAwait(false);
        if (loaded.Failure is not null)
        {
            return loaded.Failure;
        }

        var request = loaded.Request!;
        if (request.Status != DiscountTransferStatus.PendingReview)
        {
            return DiscountReviewActionResult.Fail(
                "INVALID_STATE",
                "فقط درخواست در انتظار بررسی قابل تأیید است.");
        }

        if (!request.RelationshipVerified)
        {
            return DiscountReviewActionResult.Fail(
                "RELATIONSHIP_UNVERIFIED",
                "رابطه انتقال‌دهنده و گیرنده تأیید نشده است.");
        }

        if (request.Checks.Any(check => !check.Passed))
        {
            return DiscountReviewActionResult.Fail(
                "RULES_FAILED",
                "برخی قواعد انتقال تخفیف پاس نشده‌اند.");
        }

        var requestDocuments = await documents.ListAsync(context.TenantCode, request.Id, cancellationToken)
            .ConfigureAwait(false);
        if (request.RequiredDocuments.Any(required => !requestDocuments.Any(document =>
                document.DocumentType == required
                && document.ScanStatus == DiscountDocumentScanStatus.Clean)))
        {
            return DiscountReviewActionResult.Fail(
                "DOCUMENTS_INCOMPLETE",
                "همه مدارک لازم تأییدشده نیستند.");
        }

        try
        {
            request.Approve(timeProvider.GetUtcNow(), context.StaffName, note);
        }
        catch (InvalidOperationException exception)
        {
            return DiscountReviewActionResult.Fail("INVALID_STATE", exception.Message);
        }

        await store.SaveAsync(request, cancellationToken).ConfigureAwait(false);
        await RecordAuditAsync(
            request,
            "discount_transfer.approved",
            $"درخواست انتقال تخفیف {request.RequestNo} توسط {context.StaffName} تأیید شد.",
            context,
            cancellationToken).ConfigureAwait(false);
        await notifier.NotifyAsync(
            new DiscountTransferNotification(
                "discount_transfer.approved",
                request.TenantCode,
                request.CustomerId,
                request.RequestNo,
                request.Status,
                $"درخواست انتقال تخفیف شما تأیید شد؛ تخفیف {request.DiscountPercent}٪ قابل استفاده است."),
            cancellationToken).ConfigureAwait(false);

        LogReviewed(logger, request.RequestNo, "approved", context.StaffName);
        return DiscountReviewActionResult.Ok(request.Version, request.Status);
    }

    public async Task<DiscountReviewActionResult> RejectAsync(
        DiscountReviewActionContext context,
        string reasonCode,
        string? note,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (!DiscountReviewReasonCodes.IsKnown(reasonCode))
        {
            return DiscountReviewActionResult.Fail("REASON_CODE_INVALID", "دلیل رد معتبر نیست.");
        }

        var loaded = await LoadForActionAsync(context, cancellationToken).ConfigureAwait(false);
        if (loaded.Failure is not null)
        {
            return loaded.Failure;
        }

        var request = loaded.Request!;
        try
        {
            request.Reject(timeProvider.GetUtcNow(), reasonCode, note, context.StaffName);
        }
        catch (InvalidOperationException exception)
        {
            return DiscountReviewActionResult.Fail("INVALID_STATE", exception.Message);
        }

        await store.SaveAsync(request, cancellationToken).ConfigureAwait(false);
        await RecordAuditAsync(
            request,
            "discount_transfer.rejected",
            $"درخواست انتقال تخفیف {request.RequestNo} با دلیل {reasonCode} رد شد.",
            context,
            cancellationToken).ConfigureAwait(false);
        await notifier.NotifyAsync(
            new DiscountTransferNotification(
                "discount_transfer.rejected",
                request.TenantCode,
                request.CustomerId,
                request.RequestNo,
                request.Status,
                "درخواست انتقال تخفیف شما رد شد؛ جزئیات در پنل مشتری قابل مشاهده است."),
            cancellationToken).ConfigureAwait(false);

        LogReviewed(logger, request.RequestNo, "rejected", context.StaffName);
        return DiscountReviewActionResult.Ok(request.Version, request.Status);
    }

    public async Task<DiscountReviewActionResult> RequestDocumentsAsync(
        DiscountReviewActionContext context,
        string reasonCode,
        string? note,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (!DiscountReviewReasonCodes.IsKnown(reasonCode))
        {
            return DiscountReviewActionResult.Fail("REASON_CODE_INVALID", "دلیل درخواست مدرک معتبر نیست.");
        }

        var loaded = await LoadForActionAsync(context, cancellationToken).ConfigureAwait(false);
        if (loaded.Failure is not null)
        {
            return loaded.Failure;
        }

        var request = loaded.Request!;
        var now = timeProvider.GetUtcNow();
        try
        {
            request.RequestMoreDocuments(
                now,
                context.StaffName,
                reasonCode,
                note,
                now + options.Expiry);
        }
        catch (InvalidOperationException exception)
        {
            return DiscountReviewActionResult.Fail("INVALID_STATE", exception.Message);
        }

        await store.SaveAsync(request, cancellationToken).ConfigureAwait(false);
        await RecordAuditAsync(
            request,
            "discount_transfer.documents_requested",
            $"کارشناس {context.StaffName} برای درخواست {request.RequestNo} مدرک بیشتری خواست ({reasonCode}).",
            context,
            cancellationToken).ConfigureAwait(false);
        await notifier.NotifyAsync(
            new DiscountTransferNotification(
                "discount_transfer.documents_requested",
                request.TenantCode,
                request.CustomerId,
                request.RequestNo,
                request.Status,
                "برای ادامه بررسی، مدرک بیشتری لازم است؛ به پنل مشتری مراجعه کنید."),
            cancellationToken).ConfigureAwait(false);

        LogReviewed(logger, request.RequestNo, "documents_requested", context.StaffName);
        return DiscountReviewActionResult.Ok(request.Version, request.Status);
    }

    private async Task<(DiscountTransferRequest? Request, DiscountReviewActionResult? Failure)> LoadForActionAsync(
        DiscountReviewActionContext context,
        CancellationToken cancellationToken)
    {
        var request = await store.FindAsync(context.TenantCode, context.RequestId, cancellationToken)
            .ConfigureAwait(false);
        if (request is null)
        {
            return (null, DiscountReviewActionResult.Fail(
                "DISCOUNT_TRANSFER_NOT_FOUND",
                "درخواست انتقال تخفیف یافت نشد."));
        }

        if (request.Version != context.ExpectedVersion)
        {
            return (null, DiscountReviewActionResult.Fail(
                "VERSION_CONFLICT",
                "درخواست توسط کاربر دیگری تغییر کرده است؛ صفحه را تازه کنید."));
        }

        return (request, null);
    }

    private Task RecordAuditAsync(
        DiscountTransferRequest request,
        string action,
        string summary,
        DiscountReviewActionContext context,
        CancellationToken cancellationToken) =>
        audit.RecordAsync(
            new AuditEntry(
                action,
                summary,
                TenantCode: request.TenantCode,
                ActorId: context.StaffUserId,
                EntityType: "discount_transfer",
                EntityId: request.Id.ToString()),
            cancellationToken);

    private static DiscountTransferStatus? ParseStatus(string? value)
    {
        var normalized = (value ?? string.Empty).Replace("_", string.Empty, StringComparison.Ordinal);
        return Enum.TryParse<DiscountTransferStatus>(normalized, ignoreCase: true, out var status)
            && Enum.IsDefined(status)
                ? status
                : null;
    }

    private static DiscountReviewItem MapItem(
        DiscountTransferRequest request,
        IReadOnlyList<DiscountTransferDocument> requestDocuments) =>
        new(
            request.Id,
            request.RequestNo,
            request.Status.ToString().ToLowerInvariant(),
            request.CompanyCode,
            Mask(request.TransferorNationalId),
            Mask(request.ReceiverNationalId),
            request.SourceVehiclePlate,
            request.TargetVehiclePlate,
            request.DiscountPercent,
            request.Version,
            requestDocuments.Count(document => document.ScanStatus == DiscountDocumentScanStatus.Clean),
            request.RequiredDocuments.Count,
            request.CreatedAt,
            request.ExpiresAt,
            request.SubmittedAt,
            request.RejectionReasonCode);

    private static DiscountReviewDocument MapDocument(DiscountTransferDocument document) =>
        new(
            document.Id,
            document.DocumentType,
            document.FileName,
            document.ContentType,
            document.SizeBytes,
            document.ScanStatus.ToString().ToLowerInvariant(),
            document.OcrStatus.ToString().ToLowerInvariant(),
            document.OcrFullName,
            document.OcrBirthCertificateNo,
            document.OcrConfidence,
            document.UploadedAt);

    private static string Mask(string nationalId) =>
        nationalId.Length <= 3
            ? nationalId
            : $"{new string('*', nationalId.Length - 3)}{nationalId[^3..]}";

    private static void LogReviewed(
        ILogger logger,
        long requestNo,
        string action,
        string reviewer) =>
        LoggerMessage.Define<long, string, string>(
            LogLevel.Information,
            new EventId(5047, "DiscountTransferReviewed"),
            "Transfer #{RequestNo} {Action} by {Reviewer}.")(
            logger, requestNo, action, reviewer, null);
}

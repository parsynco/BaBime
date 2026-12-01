using System.Security.Cryptography;
using Babimeh.Application.Auditing;
using Babimeh.Application.Billing;
using Babimeh.Application.Files;
using Babimeh.Application.DiscountTransfers;
using Babimeh.Domain.DiscountTransfers;
using Microsoft.Extensions.Logging;

namespace Babimeh.Infrastructure.DiscountTransfers;

/// <summary>
/// (FR-DT-007 FR-FILE-001..004).
/// OCR
///.
/// </summary>
public sealed class DiscountTransferDocumentService(
    IDiscountTransferStore requests,
    IDiscountDocumentStore documents,
    IDiscountDocumentStorage storage,
    IDiscountDocumentScanner scanner,
    IDiscountDocumentOcr ocr,
    IFileSecurityGuard fileGuard,
    DiscountTransferOptions options,
    TimeProvider timeProvider,
    IAuditLog audit,
    IConsumptionCounter consumption,
    IQuotaGuard quota,
    IDiscountTransferNotifier notifier,
    IDiscountDocumentUploadTicketService uploadTickets,
    ILogger<DiscountTransferDocumentService> logger) : IDiscountTransferDocumentService
{
    private static readonly TimeSpan UploadTicketLifetime = TimeSpan.FromMinutes(15);

    public async Task<DiscountDocumentPresignResult> PresignAsync(
        DiscountDocumentPresignCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var request = await requests.FindAsync(command.TenantCode, command.RequestId, cancellationToken)
            .ConfigureAwait(false);
        if (request is null || request.CustomerId != command.CustomerId)
        {
            return DiscountDocumentPresignResult.Fail(
                DiscountDocumentFailure.NotFound,
                "DISCOUNT_TRANSFER_NOT_FOUND",
                "درخواست انتقال تخفیف یافت نشد.");
        }

        if (request.Status != DiscountTransferStatus.PendingDocuments)
        {
            return DiscountDocumentPresignResult.Fail(
                DiscountDocumentFailure.InvalidState,
                "DOCUMENT_UPLOAD_NOT_ALLOWED",
                "در وضعیت فعلی درخواست امکان بارگذاری مدرک نیست.");
        }

        var documentType = DiscountDocumentTypes.Normalize(command.DocumentType);
        if (documentType is null || !request.RequiredDocuments.Contains(documentType, StringComparer.Ordinal))
        {
            return DiscountDocumentPresignResult.Fail(
                DiscountDocumentFailure.InvalidInput,
                "DOCUMENT_TYPE_INVALID",
                "نوع مدرک انتخاب‌شده جزو مدارک لازم این درخواست نیست.");
        }

        if (command.SizeBytes <= 0 || command.SizeBytes > options.MaxDocumentBytes)
        {
            return DiscountDocumentPresignResult.Fail(
                DiscountDocumentFailure.TooLarge,
                "DOCUMENT_TOO_LARGE",
                "حجم مدرک باید بیشتر از صفر و حداکثر ۱۰ مگابایت باشد.");
        }

        var fileName = Path.GetFileName(command.FileName ?? string.Empty).Trim();
        if (fileName.Length is 0 or > 200)
        {
            return DiscountDocumentPresignResult.Fail(
                DiscountDocumentFailure.InvalidInput,
                "DOCUMENT_NAME_INVALID",
                "نام فایل مدرک معتبر نیست.");
        }

        var extension = Path.GetExtension(fileName).TrimStart('.').ToLowerInvariant();
        if (!DiscountDocumentFile.AllowedExtensions.TryGetValue(extension, out var expectedType))
        {
            return DiscountDocumentPresignResult.Fail(
                DiscountDocumentFailure.UnsupportedType,
                "DOCUMENT_TYPE_UNSUPPORTED",
                "فقط فایل PDF، JPG یا PNG پذیرفته می‌شود.");
        }

        if (command.DeclaredContentType is { Length: > 0 } declared
            && !string.Equals(declared, expectedType, StringComparison.OrdinalIgnoreCase))
        {
            return DiscountDocumentPresignResult.Fail(
                DiscountDocumentFailure.UnsupportedType,
                "DOCUMENT_CONTENT_INVALID",
                "نوع اعلام‌شده فایل با پسوند آن سازگار نیست.");
        }

        var expiresAt = timeProvider.GetUtcNow().Add(UploadTicketLifetime);
        var token = uploadTickets.Issue(new DiscountDocumentUploadTicket(
            request.TenantCode,
            request.CustomerId,
            request.Id,
            documentType,
            fileName,
            expectedType,
            command.SizeBytes,
            expiresAt));

        return DiscountDocumentPresignResult.Ok(token, expiresAt);
    }

    public async Task<DiscountDocumentUploadResult> UploadAsync(
        DiscountDocumentUploadCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var request = await requests.FindAsync(command.TenantCode, command.RequestId, cancellationToken)
            .ConfigureAwait(false);
        if (request is null || request.CustomerId != command.CustomerId)
        {
            return DiscountDocumentUploadResult.Fail(
                DiscountDocumentFailure.NotFound,
                "DISCOUNT_TRANSFER_NOT_FOUND",
                "درخواست انتقال تخفیف یافت نشد.");
        }

        if (request.Status != DiscountTransferStatus.PendingDocuments)
        {
            return DiscountDocumentUploadResult.Fail(
                DiscountDocumentFailure.InvalidState,
                "DOCUMENT_UPLOAD_NOT_ALLOWED",
                "در وضعیت فعلی درخواست امکان بارگذاری مدرک نیست.");
        }

        if (!await quota.CanConsumeAsync(command.TenantCode, ConsumptionKinds.Ocr, cancellationToken).ConfigureAwait(false))
        {
            return DiscountDocumentUploadResult.Fail(
                DiscountDocumentFailure.QuotaExceeded,
                "PLAN_OCR_QUOTA_EXCEEDED",
                "سهمیه پردازش مدرک (OCR) این کارگزاری به پایان رسیده است.");
        }

        var documentType = DiscountDocumentTypes.Normalize(command.DocumentType);
        if (documentType is null || !request.RequiredDocuments.Contains(documentType, StringComparer.Ordinal))
        {
            return DiscountDocumentUploadResult.Fail(
                DiscountDocumentFailure.InvalidInput,
                "DOCUMENT_TYPE_INVALID",
                "نوع مدرک انتخاب‌شده جزو مدارک لازم این درخواست نیست.");
        }

        if (command.SizeBytes <= 0 || command.SizeBytes > options.MaxDocumentBytes)
        {
            return DiscountDocumentUploadResult.Fail(
                DiscountDocumentFailure.TooLarge,
                "DOCUMENT_TOO_LARGE",
                "حجم مدرک باید بیشتر از صفر و حداکثر ۱۰ مگابایت باشد.");
        }

        var fileName = Path.GetFileName(command.FileName ?? string.Empty).Trim();
        if (fileName.Length is 0 or > 200)
        {
            return DiscountDocumentUploadResult.Fail(
                DiscountDocumentFailure.InvalidInput,
                "DOCUMENT_NAME_INVALID",
                "نام فایل مدرک معتبر نیست.");
        }

        var extension = Path.GetExtension(fileName).TrimStart('.').ToLowerInvariant();
        if (!DiscountDocumentFile.AllowedExtensions.TryGetValue(extension, out var declaredType))
        {
            return DiscountDocumentUploadResult.Fail(
                DiscountDocumentFailure.UnsupportedType,
                "DOCUMENT_TYPE_UNSUPPORTED",
                "فقط فایل PDF، JPG یا PNG پذیرفته می‌شود.");
        }

        await using var buffered = new MemoryStream();
        var copy = await CopyWithLimitAsync(
            command.Content,
            buffered,
            options.MaxDocumentBytes,
            cancellationToken).ConfigureAwait(false);
        if (!copy.Succeeded)
        {
            return DiscountDocumentUploadResult.Fail(
                DiscountDocumentFailure.TooLarge,
                "DOCUMENT_TOO_LARGE",
                "حجم مدرک باید بیشتر از صفر و حداکثر ۱۰ مگابایت باشد.");
        }

        var content = buffered.ToArray();
        var detectedType = DiscountDocumentFile.DetectContentType(content.AsSpan(0, Math.Min(16, content.Length)));
        if (detectedType is null || !string.Equals(detectedType, declaredType, StringComparison.Ordinal))
        {
            return DiscountDocumentUploadResult.Fail(
                DiscountDocumentFailure.UnsupportedType,
                "DOCUMENT_CONTENT_INVALID",
                "محتوای فایل با نوع PDF/JPG/PNG اعلام‌شده سازگار نیست.");
        }

        var guardResult = await fileGuard.ValidateAsync(
            fileName,
            detectedType,
            content.LongLength,
            new MemoryStream(content, writable: false),
            scanForMalware: false,
            cancellationToken).ConfigureAwait(false);
        if (!guardResult.Succeeded)
        {
            return DiscountDocumentUploadResult.Fail(
                DiscountDocumentFailure.UnsupportedType,
                guardResult.ErrorCode ?? "FILE_SECURITY_REJECTED",
                guardResult.ErrorMessage ?? "فایل بارگذاری‌شده توسط محافظ امنیتی رد شد.");
        }

        if (command.DeclaredContentType is { Length: > 0 } declared
            && !string.Equals(declared, detectedType, StringComparison.OrdinalIgnoreCase))
        {
            return DiscountDocumentUploadResult.Fail(
                DiscountDocumentFailure.UnsupportedType,
                "DOCUMENT_CONTENT_INVALID",
                "نوع اعلام‌شده فایل با محتوای آن سازگار نیست.");
        }

        var now = timeProvider.GetUtcNow();
        var documentId = Guid.NewGuid();
        var sha256 = Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant();

        using var scanStream = new MemoryStream(content, writable: false);
        var clean = await scanner.IsCleanAsync(scanStream, fileName, cancellationToken).ConfigureAwait(false);

        var storageKey = await storage.SaveAsync(
            command.TenantCode,
            request.Id,
            documentId,
            DiscountDocumentFile.ExtensionFor(detectedType),
            new MemoryStream(content, writable: false),
            cancellationToken).ConfigureAwait(false);

        var document = new DiscountTransferDocument(
            documentId,
            request.TenantCode,
            request.Id,
            documentType,
            fileName,
            detectedType,
            content.LongLength,
            storageKey,
            sha256,
            command.CustomerId,
            now);

        if (!clean)
        {
            document.MarkScanned(DiscountDocumentScanStatus.Quarantined, now);
            await documents.AddOrReplaceAsync(document, cancellationToken).ConfigureAwait(false);
            await audit.RecordAsync(
                new AuditEntry(
                    "discount_transfer.document_quarantined",
                    $"مدرک {documentType} درخواست {request.RequestNo} در قرنطینه قرار گرفت.",
                    TenantCode: request.TenantCode,
                    ActorId: command.CustomerId,
                    EntityType: "discount_transfer",
                    EntityId: request.Id.ToString()),
                cancellationToken).ConfigureAwait(false);

            LogQuarantined(logger, request.RequestNo, documentType);
            return DiscountDocumentUploadResult.Fail(
                DiscountDocumentFailure.Malware,
                "DOCUMENT_MALWARE_DETECTED",
                "فایل بارگذاری‌شده آلوده تشخیص داده شد و قرنطینه شد؛ فایل سالم دیگری بارگذاری کنید.");
        }

        document.MarkScanned(DiscountDocumentScanStatus.Clean, now);

        using var ocrStream = new MemoryStream(content, writable: false);
        var ocrResult = await ocr.ExtractAsync(documentType, fileName, ocrStream, cancellationToken)
            .ConfigureAwait(false);
        await consumption.RecordAsync(request.TenantCode, ConsumptionKinds.Ocr, cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        document.ApplyOcr(ocrResult);

        await documents.AddOrReplaceAsync(document, cancellationToken).ConfigureAwait(false);
        await audit.RecordAsync(
            new AuditEntry(
                "discount_transfer.document_uploaded",
                $"مدرک {documentType} برای درخواست {request.RequestNo} بارگذاری شد.",
                TenantCode: request.TenantCode,
                ActorId: command.CustomerId,
                EntityType: "discount_transfer",
                EntityId: request.Id.ToString()),
            cancellationToken).ConfigureAwait(false);

        var all = await documents.ListAsync(request.TenantCode, request.Id, cancellationToken)
            .ConfigureAwait(false);
        var complete = request.RequiredDocuments.All(required =>
            all.Any(current =>
                current.DocumentType == required
                && current.ScanStatus == DiscountDocumentScanStatus.Clean));

        if (!complete)
        {
            LogUploaded(logger, request.RequestNo, documentType, ocrResult is null);
            return DiscountDocumentUploadResult.Ok(request, document, awaitingMoreDocuments: true);
        }

        request.MarkPendingReview(now);
        await requests.SaveAsync(request, cancellationToken).ConfigureAwait(false);
        await audit.RecordAsync(
            new AuditEntry(
                "discount_transfer.pending_review",
                $"مدارک درخواست {request.RequestNo} کامل شد و برای بررسی کارشناس ارسال شد.",
                TenantCode: request.TenantCode,
                ActorId: command.CustomerId,
                EntityType: "discount_transfer",
                EntityId: request.Id.ToString()),
            cancellationToken).ConfigureAwait(false);

        await notifier.NotifyAsync(
            new DiscountTransferNotification(
                "discount_transfer.pending_review",
                request.TenantCode,
                request.CustomerId,
                request.RequestNo,
                request.Status,
                "مدارک شما دریافت شد و درخواست در صف بررسی کارشناس قرار گرفت."),
            cancellationToken).ConfigureAwait(false);

        LogReady(logger, request.RequestNo);
        return DiscountDocumentUploadResult.Ok(request, document, awaitingMoreDocuments: false);
    }

    public async Task<IReadOnlyList<DiscountTransferDocument>?> ListAsync(
        string tenantCode,
        Guid customerId,
        Guid requestId,
        CancellationToken cancellationToken = default)
    {
        var request = await requests.FindAsync(tenantCode, requestId, cancellationToken).ConfigureAwait(false);
        if (request is null || request.CustomerId != customerId)
        {
            return null;
        }

        return await documents.ListAsync(tenantCode, requestId, cancellationToken).ConfigureAwait(false);
    }

    public async Task<DiscountDocumentDownloadResult> OpenAsync(
        string tenantCode,
        Guid? customerId,
        Guid requestId,
        Guid documentId,
        CancellationToken cancellationToken = default)
    {
        var request = await requests.FindAsync(tenantCode, requestId, cancellationToken).ConfigureAwait(false);
        if (request is null || (customerId is { } owner && request.CustomerId != owner))
        {
            return DiscountDocumentDownloadResult.Fail(
                DiscountDocumentFailure.NotFound,
                "DOCUMENT_NOT_FOUND",
                "مدرک یافت نشد.");
        }

        var document = await documents.FindAsync(tenantCode, requestId, documentId, cancellationToken)
            .ConfigureAwait(false);
        if (document is null || document.ScanStatus != DiscountDocumentScanStatus.Clean)
        {
            return DiscountDocumentDownloadResult.Fail(
                DiscountDocumentFailure.NotFound,
                "DOCUMENT_NOT_FOUND",
                "مدرک یافت نشد.");
        }

        var stream = await storage.OpenReadAsync(document.StorageKey, cancellationToken).ConfigureAwait(false);
        if (stream is null)
        {
            return DiscountDocumentDownloadResult.Fail(
                DiscountDocumentFailure.NotFound,
                "DOCUMENT_NOT_FOUND",
                "مدرک یافت نشد.");
        }

        return DiscountDocumentDownloadResult.Ok(
            new DiscountDocumentContent(document.FileName, document.ContentType, stream));
    }

    private static async Task<(bool Succeeded, long Length)> CopyWithLimitAsync(
        Stream source,
        Stream destination,
        long limit,
        CancellationToken cancellationToken)
    {
        var buffer = new byte[81920];
        long total = 0;

        while (true)
        {
            var read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                return (total > 0, total);
            }

            total += read;
            if (total > limit)
            {
                return (false, total);
            }

            await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
        }
    }

    private static void LogUploaded(
        ILogger logger,
        long requestNo,
        string documentType,
        bool ocrUnavailable) =>
        LoggerMessage.Define<long, string, bool>(
            LogLevel.Information,
            new EventId(5044, "DiscountDocumentUploaded"),
            "Document {DocumentType} uploaded for transfer #{RequestNo}; OCR unavailable={OcrUnavailable}.")(
            logger, requestNo, documentType, ocrUnavailable, null);

    private static void LogReady(ILogger logger, long requestNo) =>
        LoggerMessage.Define<long>(
            LogLevel.Information,
            new EventId(5045, "DiscountDocumentsComplete"),
            "Transfer #{RequestNo} documents are complete and queued for expert review.")(
            logger, requestNo, null);

    private static void LogQuarantined(ILogger logger, long requestNo, string documentType) =>
        LoggerMessage.Define<long, string>(
            LogLevel.Warning,
            new EventId(5046, "DiscountDocumentQuarantined"),
            "Document {DocumentType} for transfer #{RequestNo} was quarantined by malware scan.")(
            logger, requestNo, documentType, null);
}

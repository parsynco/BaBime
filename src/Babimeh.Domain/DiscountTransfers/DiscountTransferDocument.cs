namespace Babimeh.Domain.DiscountTransfers;

public enum DiscountDocumentScanStatus
{
    Pending = 0,
    Clean = 1,
    Quarantined = 2,
}

public enum DiscountDocumentOcrStatus
{
    NotRequested = 0,
    Completed = 1,
    Unavailable = 2,
}

public sealed record DiscountDocumentOcrResult(
    string? FullName,
    string? BirthCertificateNo,
    double Confidence)
{
    public bool HasNameAndCertificate =>
        !string.IsNullOrWhiteSpace(FullName) && !string.IsNullOrWhiteSpace(BirthCertificateNo);
}

/// <summary>
/// (FR-FILE-002/003). storage
/// / OCR
///.
/// </summary>
public sealed class DiscountTransferDocument
{
    public DiscountTransferDocument(
        Guid id,
        string tenantCode,
        Guid requestId,
        string documentType,
        string fileName,
        string contentType,
        long sizeBytes,
        string storageKey,
        string sha256,
        Guid uploadedBy,
        DateTimeOffset uploadedAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(documentType);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);
        ArgumentException.ThrowIfNullOrWhiteSpace(storageKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(sha256);

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sizeBytes);

        Id = id;
        TenantCode = tenantCode;
        RequestId = requestId;
        DocumentType = documentType;
        FileName = fileName;
        ContentType = contentType;
        SizeBytes = sizeBytes;
        StorageKey = storageKey;
        Sha256 = sha256;
        UploadedBy = uploadedBy;
        UploadedAt = uploadedAt;
        ScanStatus = DiscountDocumentScanStatus.Pending;
        OcrStatus = DiscountDocumentOcrStatus.NotRequested;
    }

    public Guid Id { get; }
    public string TenantCode { get; }
    public Guid RequestId { get; }
    public string DocumentType { get; }
    public string FileName { get; }
    public string ContentType { get; }
    public long SizeBytes { get; }
    public string StorageKey { get; }
    public string Sha256 { get; }
    public Guid UploadedBy { get; }
    public DateTimeOffset UploadedAt { get; }
    public DiscountDocumentScanStatus ScanStatus { get; private set; }
    public DateTimeOffset? ScannedAt { get; private set; }
    public DiscountDocumentOcrStatus OcrStatus { get; private set; }
    public string? OcrFullName { get; private set; }
    public string? OcrBirthCertificateNo { get; private set; }
    public double? OcrConfidence { get; private set; }

    public bool UsableForReview =>
        ScanStatus == DiscountDocumentScanStatus.Clean
        && OcrStatus != DiscountDocumentOcrStatus.NotRequested;

    /// <summary> Malware scan (FR-FILE-003).</summary>
    public void MarkScanned(DiscountDocumentScanStatus status, DateTimeOffset now)
    {
        if (ScanStatus != DiscountDocumentScanStatus.Pending)
        {
            throw new InvalidOperationException("Document has already been scanned.");
        }

        ScanStatus = status;
        ScannedAt = now;
    }

    /// <summary>
    /// Rehydrates a persisted document with its scan/OCR results.
    /// Persistence layer only.
    /// </summary>
    public static DiscountTransferDocument Restore(
        Guid id,
        string tenantCode,
        Guid requestId,
        string documentType,
        string fileName,
        string contentType,
        long sizeBytes,
        string storageKey,
        string sha256,
        Guid uploadedBy,
        DateTimeOffset uploadedAt,
        DiscountDocumentScanStatus scanStatus,
        DateTimeOffset? scannedAt,
        DiscountDocumentOcrStatus ocrStatus,
        string? ocrFullName,
        string? ocrBirthCertificateNo,
        double? ocrConfidence)
    {
        return new DiscountTransferDocument(
            id,
            tenantCode,
            requestId,
            documentType,
            fileName,
            contentType,
            sizeBytes,
            storageKey,
            sha256,
            uploadedBy,
            uploadedAt)
        {
            ScanStatus = scanStatus,
            ScannedAt = scannedAt,
            OcrStatus = ocrStatus,
            OcrFullName = ocrFullName,
            OcrBirthCertificateNo = ocrBirthCertificateNo,
            OcrConfidence = ocrConfidence,
        };
    }

    /// <summary> OCR (FR-DT-013).</summary>
    public void ApplyOcr(DiscountDocumentOcrResult? result)
    {
        if (ScanStatus == DiscountDocumentScanStatus.Quarantined)
        {
            throw new InvalidOperationException("Quarantined document cannot be processed.");
        }

        OcrStatus = result is null
            ? DiscountDocumentOcrStatus.Unavailable
            : DiscountDocumentOcrStatus.Completed;

        OcrFullName = result?.FullName;
        OcrBirthCertificateNo = result?.BirthCertificateNo;
        OcrConfidence = result?.Confidence;
    }
}

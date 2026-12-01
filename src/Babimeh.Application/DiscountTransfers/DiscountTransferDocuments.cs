using Babimeh.Domain.DiscountTransfers;

namespace Babimeh.Application.DiscountTransfers;

public static class DiscountDocumentTypes
{
    public const string BirthCertificate = "birth_certificate";
    public const string NationalIdCard = "national_id_card";
    public const string VehicleCard = "vehicle_card";
    public const string TransferCommitment = "transfer_commitment";

    public static readonly IReadOnlyList<string> All =
    [
        BirthCertificate,
        NationalIdCard,
        VehicleCard,
        TransferCommitment,
    ];

    public static string? Normalize(string? value)
    {
        var normalized = (value ?? string.Empty).Trim().ToLowerInvariant();
        return All.Contains(normalized, StringComparer.Ordinal) ? normalized : null;
    }
}

/// <summary>
/// Validate actual file type by byte signature (FR-FILE-001) /Content-Type
///.
/// </summary>
public static class DiscountDocumentFile
{
    public static readonly IReadOnlyDictionary<string, string> AllowedExtensions =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["pdf"] = "application/pdf",
            ["jpg"] = "image/jpeg",
            ["jpeg"] = "image/jpeg",
            ["png"] = "image/png",
        };

    public static string? DetectContentType(ReadOnlySpan<byte> header)
    {
        if (header.Length >= 5
            && header[0] == (byte)'%' && header[1] == (byte)'P'
            && header[2] == (byte)'D' && header[3] == (byte)'F' && header[4] == (byte)'-')
        {
            return "application/pdf";
        }

        if (header.Length >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF)
        {
            return "image/jpeg";
        }

        if (header.Length >= 8
            && header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47
            && header[4] == 0x0D && header[5] == 0x0A && header[6] == 0x1A && header[7] == 0x0A)
        {
            return "image/png";
        }

        return null;
    }

    public static string ExtensionFor(string contentType) => contentType switch
    {
        "application/pdf" => "pdf",
        "image/jpeg" => "jpg",
        "image/png" => "png",
        _ => throw new ArgumentOutOfRangeException(nameof(contentType)),
    };
}

public sealed record DiscountDocumentUploadCommand(
    string TenantCode,
    Guid CustomerId,
    Guid RequestId,
    string DocumentType,
    string FileName,
    string? DeclaredContentType,
    long SizeBytes,
    Stream Content);

public sealed record DiscountDocumentPresignCommand(
    string TenantCode,
    Guid CustomerId,
    Guid RequestId,
    string DocumentType,
    string FileName,
    string? DeclaredContentType,
    long SizeBytes);

/// <summary>Short-lived signed ticket for a direct upload (FR-FILE-001).</summary>
public sealed record DiscountDocumentUploadTicket(
    string TenantCode,
    Guid CustomerId,
    Guid RequestId,
    string DocumentType,
    string FileName,
    string? DeclaredContentType,
    long SizeBytes,
    DateTimeOffset ExpiresAt);

public sealed record DiscountDocumentPresignResult(
    string? Token,
    DateTimeOffset? ExpiresAt,
    DiscountDocumentFailure Failure,
    string? ErrorCode,
    string? ErrorMessage)
{
    public bool Succeeded => Failure == DiscountDocumentFailure.None && Token is not null && ExpiresAt is not null;

    public static DiscountDocumentPresignResult Ok(string token, DateTimeOffset expiresAt) =>
        new(token, expiresAt, DiscountDocumentFailure.None, null, null);

    public static DiscountDocumentPresignResult Fail(
        DiscountDocumentFailure failure,
        string code,
        string message) =>
        new(null, null, failure, code, message);
}

public enum DiscountDocumentFailure
{
    None = 0,
    InvalidInput = 1,
    NotFound = 2,
    InvalidState = 3,
    UnsupportedType = 4,
    TooLarge = 5,
    Malware = 6,
    StorageFailure = 7,
    QuotaExceeded = 8,
}

public sealed record DiscountDocumentUploadResult(
    DiscountTransferRequest? Request,
    DiscountTransferDocument? Document,
    DiscountDocumentFailure Failure,
    string? ErrorCode,
    string? ErrorMessage,
    bool AwaitingMoreDocuments = false)
{
    public bool Succeeded => Failure == DiscountDocumentFailure.None && Document is not null && Request is not null;

    public static DiscountDocumentUploadResult Ok(
        DiscountTransferRequest request,
        DiscountTransferDocument document,
        bool awaitingMoreDocuments) =>
        new(request, document, DiscountDocumentFailure.None, null, null, awaitingMoreDocuments);

    public static DiscountDocumentUploadResult Fail(
        DiscountDocumentFailure failure,
        string code,
        string message) =>
        new(null, null, failure, code, message);
}

public sealed record DiscountDocumentContent(string FileName, string ContentType, Stream Content);

public sealed record DiscountDocumentDownloadResult(
    DiscountDocumentContent? Content,
    DiscountDocumentFailure Failure,
    string? ErrorCode,
    string? ErrorMessage)
{
    public bool Succeeded => Failure == DiscountDocumentFailure.None && Content is not null;

    public static DiscountDocumentDownloadResult Ok(DiscountDocumentContent content) =>
        new(content, DiscountDocumentFailure.None, null, null);

    public static DiscountDocumentDownloadResult Fail(
        DiscountDocumentFailure failure,
        string code,
        string message) =>
        new(null, failure, code, message);
}

public interface IDiscountTransferDocumentService
{
    /// <summary>Validates metadata and issues a short-lived direct-upload ticket.</summary>
    Task<DiscountDocumentPresignResult> PresignAsync(
        DiscountDocumentPresignCommand command,
        CancellationToken cancellationToken = default);

    Task<DiscountDocumentUploadResult> UploadAsync(
        DiscountDocumentUploadCommand command,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<DiscountTransferDocument>?> ListAsync(
        string tenantCode,
        Guid customerId,
        Guid requestId,
        CancellationToken cancellationToken = default);

    /// <summary>customerId tenant expert access cross-tenant always returns 404.</summary>
    Task<DiscountDocumentDownloadResult> OpenAsync(
        string tenantCode,
        Guid? customerId,
        Guid requestId,
        Guid documentId,
        CancellationToken cancellationToken = default);
}

public interface IDiscountDocumentUploadTicketService
{
    string Issue(DiscountDocumentUploadTicket ticket);

    DiscountDocumentUploadTicket? Validate(string token);
}

public interface IDiscountDocumentStore
{
    Task AddOrReplaceAsync(DiscountTransferDocument document, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<DiscountTransferDocument>> ListAsync(
        string tenantCode,
        Guid requestId,
        CancellationToken cancellationToken = default);

    Task<DiscountTransferDocument?> FindAsync(
        string tenantCode,
        Guid requestId,
        Guid documentId,
        CancellationToken cancellationToken = default);

    /// <summary>FR-FILE-005: removes metadata; the caller deletes the stored file.</summary>
    Task<bool> DeleteAsync(
        string tenantCode,
        Guid requestId,
        Guid documentId,
        CancellationToken cancellationToken = default);
}

/// <summary>Store file outside database; storage key is independent of user-supplied name.</summary>
public interface IDiscountDocumentStorage
{
    Task<string> SaveAsync(
        string tenantCode,
        Guid requestId,
        Guid documentId,
        string extension,
        Stream content,
        CancellationToken cancellationToken = default);

    Task<Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken = default);

    Task DeleteAsync(string storageKey, CancellationToken cancellationToken = default);
}

/// <summary>Malware scan (FR-FILE-003) S9 implementation is mock and deterministic.</summary>
public interface IDiscountDocumentScanner
{
    Task<bool> IsCleanAsync(Stream content, string fileName, CancellationToken cancellationToken = default);
}

/// <summary>Extract birth-certificate fields (FR-DT-013) S9 implementation is mock.</summary>
public interface IDiscountDocumentOcr
{
    Task<DiscountDocumentOcrResult?> ExtractAsync(
        string documentType,
        string fileName,
        Stream content,
        CancellationToken cancellationToken = default);
}

public sealed record DiscountTransferNotification(
    string Type,
    string TenantCode,
    Guid CustomerId,
    long RequestNo,
    DiscountTransferStatus Status,
    string Message);

/// <summary>N-12..14 notifications; S9 implementation is log/light outbox only.</summary>
public interface IDiscountTransferNotifier
{
    Task NotifyAsync(DiscountTransferNotification notification, CancellationToken cancellationToken = default);
}

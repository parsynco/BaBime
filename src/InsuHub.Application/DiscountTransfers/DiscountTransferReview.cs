using InsuHub.Domain.DiscountTransfers;

namespace InsuHub.Application.DiscountTransfers;

public static class DiscountReviewReasonCodes
{
    public const string DocumentsIncomplete = "DOCUMENTS_INCOMPLETE";
    public const string DocumentsMismatch = "DOCUMENTS_MISMATCH";
    public const string IdentityMismatch = "IDENTITY_MISMATCH";
    public const string RuleViolation = "RULE_VIOLATION";
    public const string Other = "OTHER";

    public static readonly IReadOnlyList<string> All =
    [
        DocumentsIncomplete,
        DocumentsMismatch,
        IdentityMismatch,
        RuleViolation,
        Other,
    ];

    public static bool IsKnown(string? code) =>
        !string.IsNullOrWhiteSpace(code) && All.Contains(code, StringComparer.Ordinal);
}

public sealed record DiscountReviewQuery(string? Status, string? Search, int Take = 50);

public sealed record DiscountReviewSummary(
    int PendingReview,
    int PendingDocuments,
    int ApprovedToday,
    int Expired);

public sealed record DiscountReviewItem(
    Guid RequestId,
    long RequestNo,
    string Status,
    string CompanyCode,
    string TransferorMasked,
    string ReceiverMasked,
    string SourcePlate,
    string TargetPlate,
    int DiscountPercent,
    int Version,
    int DocumentCount,
    int RequiredDocumentCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    DateTimeOffset? SubmittedAt,
    string? RejectionReasonCode);

public sealed record DiscountReviewListView(
    DiscountReviewSummary Summary,
    IReadOnlyList<DiscountReviewItem> Items);

public sealed record DiscountReviewDocument(
    Guid Id,
    string DocumentType,
    string FileName,
    string ContentType,
    long SizeBytes,
    string ScanStatus,
    string OcrStatus,
    string? OcrFullName,
    string? OcrBirthCertificateNo,
    double? OcrConfidence,
    DateTimeOffset UploadedAt);

public sealed record DiscountReviewDetail(
    DiscountReviewItem Item,
    string Relationship,
    bool RelationshipVerified,
    string VerificationMethod,
    string RuleSetCode,
    int RuleSetVersion,
    IReadOnlyList<DiscountValidationCheck> Checks,
    IReadOnlyList<string> RequiredDocuments,
    string? RejectionReason,
    string? ReviewNote,
    string? ReviewerName,
    DateTimeOffset? ReviewedAt,
    IReadOnlyList<DiscountReviewDocument> Documents,
    IReadOnlyList<DiscountTransferEvent> Events,
    IReadOnlyList<string> ReasonCodes);

public sealed record DiscountReviewActionContext(
    string TenantCode,
    Guid RequestId,
    int ExpectedVersion,
    Guid StaffUserId,
    string StaffName);

public sealed record DiscountReviewActionResult(
    bool Succeeded,
    string? ErrorCode,
    string? ErrorMessage,
    int? Version = null,
    DiscountTransferStatus? Status = null)
{
    public static DiscountReviewActionResult Ok(int version, DiscountTransferStatus status) =>
        new(true, null, null, version, status);

    public static DiscountReviewActionResult Fail(string code, string message) =>
        new(false, code, message);
}

/// <summary>
/// Discount transfer expert queue and actions (S9). tenant-scoped expectedVersion
/// prevents concurrent actions; approval is only possible with complete documents and passing rules.
/// </summary>
public interface IDiscountTransferReviewService
{
    Task<DiscountReviewListView> ListAsync(
        string tenantCode,
        DiscountReviewQuery query,
        CancellationToken cancellationToken = default);

    Task<DiscountReviewDetail?> GetAsync(
        string tenantCode,
        Guid requestId,
        CancellationToken cancellationToken = default);

    Task<DiscountReviewActionResult> ApproveAsync(
        DiscountReviewActionContext context,
        string? note,
        CancellationToken cancellationToken = default);

    Task<DiscountReviewActionResult> RejectAsync(
        DiscountReviewActionContext context,
        string reasonCode,
        string? note,
        CancellationToken cancellationToken = default);

    Task<DiscountReviewActionResult> RequestDocumentsAsync(
        DiscountReviewActionContext context,
        string reasonCode,
        string? note,
        CancellationToken cancellationToken = default);
}

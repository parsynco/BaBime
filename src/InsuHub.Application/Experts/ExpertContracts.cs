namespace InsuHub.Application.Experts;

/// <summary>
/// Standard expert action reasons (FR-EXP-005/006). Stable ID for API/reporting;
/// Persian labels are kept in SPA so text remains editable.
/// </summary>
public static class ExpertReasonCodes
{
    public const string DocumentsMismatch = "DOCUMENTS_MISMATCH";
    public const string VehicleMismatch = "VEHICLE_MISMATCH";
    public const string PremiumMismatch = "PREMIUM_MISMATCH";
    public const string NotIssuable = "POLICY_NOT_ISSUABLE";
    public const string DuplicateRequest = "DUPLICATE_REQUEST";
    public const string Other = "OTHER";

    public static readonly IReadOnlyList<string> All =
    [
        DocumentsMismatch,
        VehicleMismatch,
        PremiumMismatch,
        NotIssuable,
        DuplicateRequest,
        Other,
    ];

    public static bool IsKnown(string? code) =>
        !string.IsNullOrWhiteSpace(code) && All.Contains(code, StringComparer.Ordinal);
}

public sealed record ExpertQueueQuery(string? Status, string? Search, int Take = 50);

public sealed record ExpertQueueSummary(
    int PendingReview,
    int PendingDocuments,
    int IssuedToday,
    int Overdue);

public sealed record ExpertQueueItem(
    string OrderId,
    long OrderNo,
    string Status,
    string CompanyCode,
    string CompanyName,
    long TotalAmount,
    string? VehiclePlate,
    string? VehiclePlateDisplay,
    string? MaskedNationalId,
    string? ReviewReasonCode,
    string? RejectionReasonCode,
    string? AssignedExpertName,
    string? PolicyNumber,
    DateTimeOffset CreatedAt,
    DateTimeOffset? PaidAt,
    int WaitingMinutes,
    int Version,
    bool Overdue);

public sealed record ExpertQueueView(ExpertQueueSummary Summary, IReadOnlyList<ExpertQueueItem> Items);

public sealed record ExpertCaseService(string Service, string Status, string? ErrorCode);

public sealed record ExpertCaseEvent(string Type, string? From, string To, DateTimeOffset At, string ActorType);

public sealed record CaseNote(
    Guid Id,
    string OrderId,
    Guid AuthorId,
    string AuthorName,
    string Body,
    DateTimeOffset CreatedAt);

public sealed record ExpertCaseDetail(
    ExpertQueueItem Item,
    string? CustomerPhoneMasked,
    string? Decision,
    DateTimeOffset? InquiryCompletedAt,
    IReadOnlyList<ExpertCaseService> Verification,
    IReadOnlyList<ExpertCaseEvent> Events,
    string? ReviewNote,
    string? AssignedExpertId,
    DateTimeOffset? AssignedAt,
    bool CanIssue,
    IReadOnlyList<string> ReasonCodes,
    IReadOnlyList<CaseNote>? Notes = null);

public sealed record ExpertActionContext(
    string TenantCode,
    string OrderId,
    int ExpectedVersion,
    Guid StaffUserId,
    string StaffName);

public sealed record ExpertActionResult(
    bool Succeeded,
    string? ErrorCode,
    string? ErrorMessage,
    string? PolicyNumber = null,
    int? Version = null)
{
    public static ExpertActionResult Ok(string? policyNumber = null, int? version = null) =>
        new(true, null, null, policyNumber, version);

    public static ExpertActionResult Fail(string code, string message) =>
        new(false, code, message);
}

/// <summary>
/// Expert queue and actions (S7). All operations are tenant-scoped and use
/// <see cref="ExpertActionContext.ExpectedVersion"/> to prevent concurrent issuance (FR-EXP-012).
/// </summary>
public interface IExpertQueueService
{
    Task<ExpertQueueView> ListAsync(string tenantCode, ExpertQueueQuery query, CancellationToken cancellationToken = default);

    /// <summary>
    /// Aggregates the queue across multiple tenants a user serves (multi-tenant issuer, doc 27/R6).
    /// </summary>
    Task<ExpertQueueView> ListForTenantsAsync(IReadOnlyList<string> tenantCodes, ExpertQueueQuery query, CancellationToken cancellationToken = default);

    Task<ExpertCaseDetail?> GetAsync(string tenantCode, string orderId, CancellationToken cancellationToken = default);

    Task<ExpertActionResult> AssignAsync(ExpertActionContext context, CancellationToken cancellationToken = default);

    /// <summary>Approve case and issue; with manual policy number or through company adapter (FR-EXP-004/010).</summary>
    Task<ExpertActionResult> ApproveAsync(
        ExpertActionContext context,
        string? policyNumber,
        string? trackingCode,
        string? note,
        CancellationToken cancellationToken = default);

    Task<ExpertActionResult> RejectAsync(
        ExpertActionContext context,
        string reasonCode,
        string? note,
        CancellationToken cancellationToken = default);

    Task<ExpertActionResult> RequestDocumentsAsync(
        ExpertActionContext context,
        string reasonCode,
        string? note,
        CancellationToken cancellationToken = default);

    Task<ExpertActionResult> EscalateAsync(
        ExpertActionContext context,
        string? note,
        CancellationToken cancellationToken = default);

    Task<ExpertActionResult> AddNoteAsync(
        ExpertActionContext context,
        string body,
        CancellationToken cancellationToken = default);

    Task<ExpertActionResult> ReturnToSupportAsync(
        ExpertActionContext context,
        string reasonCode,
        string? note,
        CancellationToken cancellationToken = default);

    Task<ExpertActionResult> ReturnToSellerAsync(
        ExpertActionContext context,
        string reasonCode,
        string? note,
        CancellationToken cancellationToken = default);

    Task<ExpertActionResult> ResolveReturnAsync(
        ExpertActionContext context,
        string? note,
        CancellationToken cancellationToken = default);

    Task<ExpertActionResult> ForwardToSellerAsync(
        ExpertActionContext context,
        string reasonCode,
        string? note,
        CancellationToken cancellationToken = default);

    Task<ExpertActionResult> ForwardToSupportAsync(
        ExpertActionContext context,
        string reasonCode,
        string? note,
        CancellationToken cancellationToken = default);
}

public interface ICaseNoteStore
{
    Task AddAsync(CaseNote note, string tenantCode, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<CaseNote>> ListForOrderAsync(
        string tenantCode,
        string orderId,
        CancellationToken cancellationToken = default);
}

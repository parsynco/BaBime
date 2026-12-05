namespace InsuHub.Domain.DiscountTransfers;

public enum DiscountTransferStatus
{
    Draft = 0,
    PendingDocuments = 1,
    PendingReview = 2,
    Approved = 3,
    Rejected = 4,
    Expired = 5,
}

public sealed record DiscountTransferEvent(
    string Type,
    DiscountTransferStatus? From,
    DiscountTransferStatus To,
    DateTimeOffset At,
    string ActorType = "customer");

/// <summary>
/// (.x). RuleSet
/// snapshot.
/// </summary>
public sealed class DiscountTransferRequest
{
    private readonly List<DiscountTransferEvent> _events = new();

    public DiscountTransferRequest(
        Guid id,
        long requestNo,
        string tenantCode,
        Guid customerId,
        string companyCode,
        string transferorNationalId,
        string receiverNationalId,
        TransferRelationship relationship,
        bool relationshipVerified,
        RelationshipVerificationMethod verificationMethod,
        string sourceVehiclePlate,
        string targetVehiclePlate,
        string targetVehicleCategory,
        int targetVehicleYear,
        long targetVehicleValue,
        int targetClaimCount,
        int transferorDiscountPercent,
        int discountPercent,
        string ruleSetCode,
        int ruleSetVersion,
        IReadOnlyList<DiscountValidationCheck> checks,
        IReadOnlyList<string> requiredDocuments,
        DateTimeOffset legalAcceptedAt,
        DateTimeOffset createdAt,
        DateTimeOffset expiresAt)
    {
        if (discountPercent is < 0 or > DiscountTransferRuleSet.LegalDiscountCap)
        {
            throw new ArgumentOutOfRangeException(nameof(discountPercent));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(transferorNationalId);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceVehiclePlate);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetVehiclePlate);

        Id = id;
        RequestNo = requestNo;
        TenantCode = tenantCode;
        CustomerId = customerId;
        CompanyCode = companyCode;
        TransferorNationalId = transferorNationalId;
        ReceiverNationalId = receiverNationalId;
        Relationship = relationship;
        RelationshipVerified = relationshipVerified;
        VerificationMethod = verificationMethod;
        SourceVehiclePlate = sourceVehiclePlate;
        TargetVehiclePlate = targetVehiclePlate;
        TargetVehicleCategory = targetVehicleCategory;
        TargetVehicleYear = targetVehicleYear;
        TargetVehicleValue = targetVehicleValue;
        TargetClaimCount = targetClaimCount;
        TransferorDiscountPercent = transferorDiscountPercent;
        DiscountPercent = discountPercent;
        RuleSetCode = ruleSetCode;
        RuleSetVersion = ruleSetVersion;
        Checks = checks;
        RequiredDocuments = requiredDocuments;
        LegalAcceptedAt = legalAcceptedAt;
        CreatedAt = createdAt;
        UpdatedAt = createdAt;
        ExpiresAt = expiresAt;
        Status = DiscountTransferStatus.PendingDocuments;
        _events.Add(new DiscountTransferEvent(
            "discount_transfer.created", null, Status, createdAt));
    }

    public Guid Id { get; }
    public long RequestNo { get; }
    public string TenantCode { get; }
    public Guid CustomerId { get; }
    public string CompanyCode { get; }
    public string TransferorNationalId { get; }
    public string ReceiverNationalId { get; }
    public TransferRelationship Relationship { get; }
    public bool RelationshipVerified { get; }
    public RelationshipVerificationMethod VerificationMethod { get; }
    public string SourceVehiclePlate { get; }
    public string TargetVehiclePlate { get; }
    public string TargetVehicleCategory { get; }
    public int TargetVehicleYear { get; }
    public long TargetVehicleValue { get; }
    public int TargetClaimCount { get; }
    public int TransferorDiscountPercent { get; }
    public int DiscountPercent { get; }
    public string RuleSetCode { get; }
    public int RuleSetVersion { get; }
    public IReadOnlyList<DiscountValidationCheck> Checks { get; }
    public IReadOnlyList<string> RequiredDocuments { get; }
    public DateTimeOffset LegalAcceptedAt { get; }
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public DiscountTransferStatus Status { get; private set; }
    public int Version { get; private set; } = 1;
    public string? RejectionReason { get; private set; }
    public string? RejectionReasonCode { get; private set; }
    public string? ReviewNote { get; private set; }
    public string? ReviewerName { get; private set; }
    public DateTimeOffset? SubmittedAt { get; private set; }
    public DateTimeOffset? ReviewedAt { get; private set; }
    public DateTimeOffset? ApprovedAt { get; private set; }
    public DateTimeOffset? RejectedAt { get; private set; }
    public DateTimeOffset? ExpiredAt { get; private set; }
    public IReadOnlyList<DiscountTransferEvent> Events => _events;

    /// <summary> (FR-DT-007).</summary>
    public void MarkPendingReview(DateTimeOffset now, string actorType = "system")
    {
        if (Status != DiscountTransferStatus.PendingDocuments)
        {
            throw new InvalidOperationException($"Discount transfer cannot enter review from state {Status}.");
        }

        var from = Status;
        Status = DiscountTransferStatus.PendingReview;
        SubmittedAt ??= now;
        Touch(now);
        _events.Add(new DiscountTransferEvent(
            "discount_transfer.pending_review", from, Status, now, actorType));
    }

    /// <summary>
    /// pending_review → approved (.).
    /// Snapshot.
    /// </summary>
    public void Approve(DateTimeOffset now, string reviewerName, string? note)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reviewerName);

        if (Status != DiscountTransferStatus.PendingReview)
        {
            throw new InvalidOperationException($"Discount transfer cannot be approved from state {Status}.");
        }

        if (!RelationshipVerified)
        {
            throw new InvalidOperationException("Discount transfer relationship has not been verified.");
        }

        if (Checks.Any(check => !check.Passed))
        {
            throw new InvalidOperationException("Discount transfer has failed rule checks.");
        }

        var from = Status;
        Status = DiscountTransferStatus.Approved;
        ReviewerName = reviewerName;
        ReviewNote = note;
        ReviewedAt = now;
        ApprovedAt = now;
        Touch(now);
        _events.Add(new DiscountTransferEvent(
            "discount_transfer.approved", from, Status, now, "staff"));
    }

    /// <summary> (FR-DT-009).</summary>
    public void Reject(DateTimeOffset now, string reasonCode, string? note, string reviewerName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reasonCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(reviewerName);

        if (Status is not (DiscountTransferStatus.PendingDocuments or DiscountTransferStatus.PendingReview))
        {
            throw new InvalidOperationException($"Discount transfer cannot be rejected from state {Status}.");
        }

        var from = Status;
        Status = DiscountTransferStatus.Rejected;
        RejectionReasonCode = reasonCode;
        RejectionReason = note;
        ReviewNote = note;
        ReviewerName = reviewerName;
        ReviewedAt = now;
        RejectedAt = now;
        Touch(now);
        _events.Add(new DiscountTransferEvent(
            "discount_transfer.rejected", from, Status, now, "staff"));
    }

    /// <summary>: pending_review → pending_documents (FR-EXP-006).</summary>
    public void RequestMoreDocuments(
        DateTimeOffset now,
        string reviewerName,
        string reasonCode,
        string? note,
        DateTimeOffset newExpiresAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reviewerName);
        ArgumentException.ThrowIfNullOrWhiteSpace(reasonCode);

        if (Status != DiscountTransferStatus.PendingReview)
        {
            throw new InvalidOperationException($"Discount transfer cannot request documents from state {Status}.");
        }

        var from = Status;
        Status = DiscountTransferStatus.PendingDocuments;
        RejectionReasonCode = reasonCode;
        ReviewNote = note;
        ReviewerName = reviewerName;
        ReviewedAt = now;
        ExpiresAt = newExpiresAt > ExpiresAt ? newExpiresAt : ExpiresAt;
        Touch(now);
        _events.Add(new DiscountTransferEvent(
            "discount_transfer.documents_requested", from, Status, now, "staff"));
    }

    /// <summary> (FR-DT-012).</summary>
    public void Expire(DateTimeOffset now)
    {
        if (Status is not (DiscountTransferStatus.PendingDocuments or DiscountTransferStatus.PendingReview))
        {
            throw new InvalidOperationException($"Discount transfer cannot expire from state {Status}.");
        }

        var from = Status;
        Status = DiscountTransferStatus.Expired;
        ExpiredAt = now;
        Touch(now);
        _events.Add(new DiscountTransferEvent(
            "discount_transfer.expired", from, Status, now, "system"));
    }

    /// <summary>
    /// Rehydrates a persisted discount-transfer request with its check snapshot and event stream.
    /// Persistence layer only; business transitions must use the domain methods.
    /// </summary>
    public static DiscountTransferRequest Restore(
        Guid id,
        long requestNo,
        string tenantCode,
        Guid customerId,
        string companyCode,
        string transferorNationalId,
        string receiverNationalId,
        TransferRelationship relationship,
        bool relationshipVerified,
        RelationshipVerificationMethod verificationMethod,
        string sourceVehiclePlate,
        string targetVehiclePlate,
        string targetVehicleCategory,
        int targetVehicleYear,
        long targetVehicleValue,
        int targetClaimCount,
        int transferorDiscountPercent,
        int discountPercent,
        string ruleSetCode,
        int ruleSetVersion,
        IReadOnlyList<DiscountValidationCheck> checks,
        IReadOnlyList<string> requiredDocuments,
        DateTimeOffset legalAcceptedAt,
        DateTimeOffset createdAt,
        DateTimeOffset updatedAt,
        DateTimeOffset expiresAt,
        DiscountTransferStatus status,
        int version,
        string? rejectionReason,
        string? rejectionReasonCode,
        string? reviewNote,
        string? reviewerName,
        DateTimeOffset? submittedAt,
        DateTimeOffset? reviewedAt,
        DateTimeOffset? approvedAt,
        DateTimeOffset? rejectedAt,
        DateTimeOffset? expiredAt,
        IEnumerable<DiscountTransferEvent> events)
    {
        ArgumentNullException.ThrowIfNull(checks);
        ArgumentNullException.ThrowIfNull(requiredDocuments);
        ArgumentNullException.ThrowIfNull(events);

        var request = new DiscountTransferRequest(
            id,
            requestNo,
            tenantCode,
            customerId,
            companyCode,
            transferorNationalId,
            receiverNationalId,
            relationship,
            relationshipVerified,
            verificationMethod,
            sourceVehiclePlate,
            targetVehiclePlate,
            targetVehicleCategory,
            targetVehicleYear,
            targetVehicleValue,
            targetClaimCount,
            transferorDiscountPercent,
            discountPercent,
            ruleSetCode,
            ruleSetVersion,
            checks,
            requiredDocuments,
            legalAcceptedAt,
            createdAt,
            expiresAt)
        {
            UpdatedAt = updatedAt,
            ExpiresAt = expiresAt,
            Status = status,
            Version = version,
            RejectionReason = rejectionReason,
            RejectionReasonCode = rejectionReasonCode,
            ReviewNote = reviewNote,
            ReviewerName = reviewerName,
            SubmittedAt = submittedAt,
            ReviewedAt = reviewedAt,
            ApprovedAt = approvedAt,
            RejectedAt = rejectedAt,
            ExpiredAt = expiredAt,
        };

        request._events.Clear();
        request._events.AddRange(events);
        return request;
    }

    private void Touch(DateTimeOffset now)
    {
        UpdatedAt = now;
        Version++;
    }

    /// <summary> FR-DT-011 « ».</summary>
    public static bool IsActive(DiscountTransferStatus status) =>
        status is DiscountTransferStatus.PendingDocuments
            or DiscountTransferStatus.PendingReview
            or DiscountTransferStatus.Approved;
}

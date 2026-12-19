using InsuHub.Domain.DiscountTransfers;
using InsuHub.Domain.Inquiries;
using InsuHub.Domain.Orders;
using InsuHub.Domain.Policies;
using InsuHub.Domain.Pricing;

namespace InsuHub.Infrastructure.Persistence.Aggregates;

internal sealed class InquiryState
{
    public Guid Id { get; set; }

    public string TenantCode { get; set; } = string.Empty;

    public Guid CustomerId { get; set; }

    public InquiryInput Input { get; set; } = null!;

    public InquiryStatus Status { get; set; }

    public InquiryDecision? Decision { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? CompletedAt { get; set; }

    public List<VerificationServiceResult> Services { get; set; } = [];
}

internal sealed class QuoteState
{
    public Guid Id { get; set; }

    public Guid InquiryId { get; set; }

    public Guid TariffId { get; set; }

    public string CompanyCode { get; set; } = string.Empty;

    public string CompanyName { get; set; } = string.Empty;

    public QuoteProductQuery Product { get; set; } = null!;

    public PremiumBreakdown Breakdown { get; set; } = null!;

    public string RuleSetCode { get; set; } = string.Empty;

    public int RuleSetVersion { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset ValidUntil { get; set; }

    public decimal CommissionPercent { get; set; }

    public QuoteStatus Status { get; set; }
}

internal sealed class QuoteSetState
{
    public string TenantCode { get; set; } = string.Empty;

    public Guid InquiryId { get; set; }

    public QuoteProductQuery Product { get; set; } = null!;

    public string RuleSetCode { get; set; } = string.Empty;

    public int RuleSetVersion { get; set; }

    public decimal DiscountPercent { get; set; }

    public DateTimeOffset GeneratedAt { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    public List<ExcludedInsurer> Excluded { get; set; } = [];
}

internal sealed class OrderState
{
    public string Id { get; set; } = string.Empty;

    public long OrderNo { get; set; }

    public string TenantCode { get; set; } = string.Empty;

    public Guid CustomerId { get; set; }

    public Guid InquiryId { get; set; }

    public Guid QuoteId { get; set; }

    public string CompanyCode { get; set; } = string.Empty;

    public string CompanyName { get; set; } = string.Empty;

    public long TotalAmount { get; set; }

    public string Status { get; set; } = "pending";

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public DateTimeOffset? PaymentDeadline { get; set; }

    public DateTimeOffset? PaidAt { get; set; }

    public Guid? PaymentId { get; set; }

    public Guid? PolicyId { get; set; }

    public Guid? AdditionalQuoteId { get; set; }

    public long AdditionalAmount { get; set; }

    public Guid? AdditionalPolicyId { get; set; }

    public string? ReviewReasonCode { get; set; }

    public string? ReviewNote { get; set; }

    public string? RejectionReasonCode { get; set; }

    public string? CancellationReason { get; set; }

    public int Version { get; set; }

    public Guid? AssignedExpertId { get; set; }

    public string? AssignedExpertName { get; set; }

    public DateTimeOffset? AssignedAt { get; set; }

    public DateTimeOffset? SlaBreachedAt { get; set; }

    public Guid? SellerId { get; set; }

    public Guid? IssuerId { get; set; }

    public Guid? AssignedSupportId { get; set; }

    public string Type { get; set; } = "standard";

    public string StatusCode { get; set; } = "pending";

    public string CreatedByRole { get; set; } = "customer";

    public bool IsCompleted { get; set; }

    public List<OrderEvent> Events { get; set; } = [];
}

internal sealed class PaymentState
{
    public Guid Id { get; set; }

    public string TenantCode { get; set; } = string.Empty;

    public string OrderId { get; set; } = string.Empty;

    public string Gateway { get; set; } = string.Empty;

    public long Amount { get; set; }

    public string IdempotencyKey { get; set; } = string.Empty;

    public PaymentStatus Status { get; set; }

    public string? Authority { get; set; }

    public string? ReferenceId { get; set; }

    public string? FailureCode { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? VerifiedAt { get; set; }

    public DateTimeOffset? RefundedAt { get; set; }

    public string? RefundReferenceId { get; set; }

    public PaymentMethod Method { get; set; }

    public Guid? SourceAccountId { get; set; } // legacy, kept for old payloads

    public string Leg { get; set; } = "customer_to_tenant";

    public Guid? VerifiedByAccountantId { get; set; }

    public DateTimeOffset? AccountantVerifiedAt { get; set; }

    // Phase 7
    public string? TrackingCode { get; set; }
    public string? SourceOwnerType { get; set; }
    public string? SourceCardNumber { get; set; }
    public string? SourceAccountNumber { get; set; }
    public string? SourceBankName { get; set; }
    public Guid? SellerId { get; set; }
    public string? SellerNameSnapshot { get; set; }
    public string? SellerPhoneSnapshot { get; set; }
    public string? SellerEmailSnapshot { get; set; }
    public Guid? ApprovedBy { get; set; }
    public string? RejectReason { get; set; }
    public string? ReceiptFileUrl { get; set; }
}

internal sealed class PolicyState
{
    public Guid Id { get; set; }

    public string TenantCode { get; set; } = string.Empty;

    public string OrderId { get; set; } = string.Empty;

    public Guid CustomerId { get; set; }

    public string CompanyCode { get; set; } = string.Empty;

    public string CompanyName { get; set; } = string.Empty;

    public string PolicyNumber { get; set; } = string.Empty;

    public string? TrackingCode { get; set; }

    public string ProductCode { get; set; } = string.Empty;

    public DateOnly StartsAt { get; set; }

    public DateOnly EndsAt { get; set; }

    public DateTimeOffset IssuedAt { get; set; }

    public IssueMode IssueMode { get; set; }

    public string? VehiclePlate { get; set; }

    public string? OwnerNationalId { get; set; }

    public long PremiumAmount { get; set; }

    public PolicyStatus Status { get; set; }

    public string? CancellationReason { get; set; }

    public DateTimeOffset? CancelledAt { get; set; }

    public int EndorsementCount { get; set; }

    public DateTimeOffset? LastEndorsedAt { get; set; }

    public string? InsurerStatus { get; set; }

    public DateTimeOffset? InsurerStatusCheckedAt { get; set; }
}

internal sealed class PolicyDocumentState
{
    public string ContentType { get; set; } = "application/pdf";

    public string FileName { get; set; } = string.Empty;

    public string StorageKey { get; set; } = string.Empty;

    public long SizeBytes { get; set; }

    public string Sha256 { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }
}

internal sealed class DiscountTransferState
{
    public Guid Id { get; set; }

    public long RequestNo { get; set; }

    public string TenantCode { get; set; } = string.Empty;

    public Guid CustomerId { get; set; }

    public string CompanyCode { get; set; } = string.Empty;

    public string TransferorNationalId { get; set; } = string.Empty;

    public string ReceiverNationalId { get; set; } = string.Empty;

    public TransferRelationship Relationship { get; set; }

    public bool RelationshipVerified { get; set; }

    public RelationshipVerificationMethod VerificationMethod { get; set; }

    public string SourceVehiclePlate { get; set; } = string.Empty;

    public string TargetVehiclePlate { get; set; } = string.Empty;

    public string TargetVehicleCategory { get; set; } = string.Empty;

    public int TargetVehicleYear { get; set; }

    public long TargetVehicleValue { get; set; }

    public int TargetClaimCount { get; set; }

    public int TransferorDiscountPercent { get; set; }

    public int DiscountPercent { get; set; }

    public string RuleSetCode { get; set; } = string.Empty;

    public int RuleSetVersion { get; set; }

    public List<DiscountValidationCheck> Checks { get; set; } = [];

    public List<string> RequiredDocuments { get; set; } = [];

    public DateTimeOffset LegalAcceptedAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    public DiscountTransferStatus Status { get; set; }

    public int Version { get; set; }

    public string? RejectionReason { get; set; }

    public string? RejectionReasonCode { get; set; }

    public string? ReviewNote { get; set; }

    public string? ReviewerName { get; set; }

    public DateTimeOffset? SubmittedAt { get; set; }

    public DateTimeOffset? ReviewedAt { get; set; }

    public DateTimeOffset? ApprovedAt { get; set; }

    public DateTimeOffset? RejectedAt { get; set; }

    public DateTimeOffset? ExpiredAt { get; set; }

    public List<DiscountTransferEvent> Events { get; set; } = [];
}

internal sealed class DiscountDocumentState
{
    public Guid Id { get; set; }

    public string TenantCode { get; set; } = string.Empty;

    public Guid RequestId { get; set; }

    public string DocumentType { get; set; } = string.Empty;

    public string FileName { get; set; } = string.Empty;

    public string ContentType { get; set; } = string.Empty;

    public long SizeBytes { get; set; }

    public string StorageKey { get; set; } = string.Empty;

    public string Sha256 { get; set; } = string.Empty;

    public Guid UploadedBy { get; set; }

    public DateTimeOffset UploadedAt { get; set; }

    public DiscountDocumentScanStatus ScanStatus { get; set; }

    public DateTimeOffset? ScannedAt { get; set; }

    public DiscountDocumentOcrStatus OcrStatus { get; set; }

    public string? OcrFullName { get; set; }

    public string? OcrBirthCertificateNo { get; set; }

    public double? OcrConfidence { get; set; }
}

internal sealed class CustomerUserState
{
    public Guid Id { get; set; }

    public string TenantCode { get; set; } = string.Empty;

    public string PhoneNumber { get; set; } = string.Empty;

    public string? Email { get; set; }

    public string? DisplayName { get; set; }

    public bool IsActive { get; set; } = true;

    public Guid? SellerId { get; set; }

    public string? NationalCode { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? LastLoginAt { get; set; }
}

internal sealed class CustomerOtpState
{
    public string TenantCode { get; set; } = string.Empty;

    public string PhoneNumber { get; set; } = string.Empty;

    public string Purpose { get; set; } = string.Empty;

    public string CodeHash { get; set; } = string.Empty;

    public DateTimeOffset ExpiresAt { get; set; }

    public int Attempts { get; set; }

    public int MaxAttempts { get; set; } = 5;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? ConsumedAt { get; set; }
}

internal sealed class OtpRequestWindowState
{
    public string TenantCode { get; set; } = string.Empty;

    public string PhoneNumber { get; set; } = string.Empty;

    public string Purpose { get; set; } = string.Empty;

    public List<DateTimeOffset> Requests { get; set; } = [];
}

internal sealed class RefreshTokenState
{
    public Guid Id { get; set; }

    public Guid CustomerUserId { get; set; }

    public string TenantCode { get; set; } = string.Empty;

    public string TokenHash { get; set; } = string.Empty;

    public string FamilyId { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    public DateTimeOffset? RevokedAt { get; set; }

    public string? ReplacedByTokenHash { get; set; }
}

internal sealed class StaffDeviceOtpState
{
    public Guid ChallengeId { get; set; }

    public Guid UserId { get; set; }

    public string Email { get; set; } = string.Empty;

    public string TenantCode { get; set; } = string.Empty;

    public string CodeHash { get; set; } = string.Empty;

    public DateTimeOffset ExpiresAt { get; set; }

    public int Attempts { get; set; }

    public int MaxAttempts { get; set; } = 3;

    public DateTimeOffset CreatedAt { get; set; }
}

internal sealed class StaffLoginAttemptState
{
    public string Email { get; set; } = string.Empty;

    public DateTimeOffset At { get; set; }

    public bool Succeeded { get; set; }

    public string? IpAddress { get; set; }
}

internal sealed class StaffPasswordResetState
{
    public Guid UserId { get; set; }

    public string Email { get; set; } = string.Empty;

    public string TokenHash { get; set; } = string.Empty;

    public DateTimeOffset ExpiresAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? ConsumedAt { get; set; }
}

internal sealed class CustomerConsentState
{
    public Guid Id { get; set; }

    public string TenantCode { get; set; } = "platform";

    public Guid CustomerId { get; set; }

    public string Kind { get; set; } = string.Empty;

    public string Version { get; set; } = string.Empty;

    public DateTimeOffset AcceptedAt { get; set; }

    public string? IpAddress { get; set; }

    public string? UserAgent { get; set; }
}

internal sealed class InAppNotificationState
{
    public Guid Id { get; set; }

    public string TenantCode { get; set; } = string.Empty;

    public Guid OwnerId { get; set; }

    public string OwnerType { get; set; } = "customer";

    public string Title { get; set; } = string.Empty;

    public string Body { get; set; } = string.Empty;

    public string? Url { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? ReadAt { get; set; }
}

internal sealed class SmsBlocklistState
{
    public string TenantCode { get; set; } = string.Empty;

    public string PhoneNumber { get; set; } = string.Empty;

    public string? Reason { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

internal sealed class FeatureFlagState
{
    public string TenantCode { get; set; } = string.Empty;

    public string Key { get; set; } = string.Empty;

    public bool Enabled { get; set; } = true;

    public DateTimeOffset UpdatedAt { get; set; }

    public string? UpdatedBy { get; set; }
}

internal sealed class TenantDomainState
{
    public string Host { get; set; } = string.Empty;

    public string TenantCode { get; set; } = string.Empty;

    public string VerificationToken { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? VerifiedAt { get; set; }
}

internal sealed class StaffRefreshTokenState
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    public string? TenantCode { get; set; }

    public Guid FamilyId { get; set; }

    public string TokenHash { get; set; } = string.Empty;

    public DateTimeOffset FamilyCreatedAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    public DateTimeOffset? RevokedAt { get; set; }

    public DateTimeOffset? ReplacedAt { get; set; }
}

internal sealed class CaseNoteState
{
    public Guid Id { get; set; }
    public string TenantCode { get; set; } = string.Empty;
    public string OrderId { get; set; } = string.Empty;
    public Guid AuthorId { get; set; }
    public string AuthorName { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
}

internal sealed class SavedVehicleState
{
    public Guid Id { get; set; }
    public string TenantCode { get; set; } = string.Empty;
    public Guid CustomerId { get; set; }
    public string Plate { get; set; } = string.Empty;
    public string? Nickname { get; set; }
    public string? OwnerNationalId { get; set; }
    public int? BirthYear { get; set; }
    public string? Mobile { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

internal sealed class RejectionReasonState
{
    public Guid Id { get; set; }
    public string TenantCode { get; set; } = "platform";
    public string Code { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool Active { get; set; } = true;
    public bool AllowFreeText { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

internal sealed class NotificationTemplateState
{
    public Guid Id { get; set; }
    public string TenantCode { get; set; } = "platform";
    public string Key { get; set; } = string.Empty;
    public string Channel { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public int Version { get; set; } = 1;
    public bool Active { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

internal sealed class NotificationPreferenceState
{
    public Guid Id { get; set; }
    public string TenantCode { get; set; } = string.Empty;
    public Guid OwnerId { get; set; }
    public string OwnerType { get; set; } = "customer";
    public bool SmsEnabled { get; set; } = true;
    public bool EmailEnabled { get; set; } = true;
    public bool InAppEnabled { get; set; } = true;
    public DateTimeOffset UpdatedAt { get; set; }
}

internal sealed class PreservationCertificateState
{
    public Guid Id { get; set; }
    public string TenantCode { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string VehiclePlate { get; set; } = string.Empty;
    public string OwnerNationalId { get; set; } = string.Empty;
    public int DiscountPercent { get; set; }
    public DateTimeOffset IssuedAt { get; set; }
    public string VerificationCode { get; set; } = string.Empty;
}

internal sealed class ApiKeyState
{
    public Guid Id { get; set; }
    public string TenantCode { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string KeyPrefix { get; set; } = string.Empty;
    public string KeyHash { get; set; } = string.Empty;
    public string[] Scopes { get; set; } = [];
    public bool Active { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ExpiresAt { get; set; }
    public DateTimeOffset? LastUsedAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
}

internal sealed class RefundRequestState
{
    public Guid Id { get; set; }
    public string TenantCode { get; set; } = string.Empty;
    public Guid InvoiceId { get; set; }
    public long Amount { get; set; }
    public string Reason { get; set; } = string.Empty;
    public string Status { get; set; } = "pending";
    public Guid? RequestedBy { get; set; }
    public Guid? ReviewedBy { get; set; }
    public string? ReviewNote { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
    public Guid? CorrectiveInvoiceId { get; set; }
}

internal sealed class DataSubjectRequestState
{
    public Guid Id { get; set; }
    public string TenantCode { get; set; } = string.Empty;
    public Guid CustomerId { get; set; }
    public string Kind { get; set; } = "access";
    public string Status { get; set; } = "pending";
    public string? Reason { get; set; }
    public string? ReviewNote { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ProcessedAt { get; set; }
    public string? ProcessedBy { get; set; }
}

internal sealed class InstallmentPlanState
{
    public Guid Id { get; set; }
    public string TenantCode { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int NumberOfInstallments { get; set; }
    public int IntervalDays { get; set; }
    public int DownPaymentPercent { get; set; }
    public int InterestRatePercent { get; set; }
    public long MinAmount { get; set; }
    public long MaxAmount { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

internal sealed class InstallmentState
{
    public Guid Id { get; set; }
    public string TenantCode { get; set; } = string.Empty;
    public Guid PlanId { get; set; }
    public string OrderId { get; set; } = string.Empty;
    public int Number { get; set; }
    public DateTimeOffset DueDate { get; set; }
    public long Amount { get; set; }
    public string Status { get; set; } = "Pending";
    public DateTimeOffset? PaidAt { get; set; }
    public string? ReferenceId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

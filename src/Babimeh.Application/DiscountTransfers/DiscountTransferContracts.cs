using Babimeh.Domain.DiscountTransfers;

namespace Babimeh.Application.DiscountTransfers;

public sealed class DiscountTransferOptions
{
    public const string SectionName = "DiscountTransfers";

    /// <summary>Document completion deadline (FR-DT-012).</summary>
    public int ExpiryDays { get; set; } = 7;

    public TimeSpan Expiry => TimeSpan.FromDays(Math.Clamp(ExpiryDays, 1, 30));

    /// <summary>Maximum file size MB (FR-FILE-001).</summary>
    public long MaxDocumentBytes { get; set; } = 10 * 1024 * 1024;

    /// <summary>Document file storage root application App_Data folder.</summary>
    public string DocumentStorageRoot { get; set; } = string.Empty;
}

public sealed class DiscountTransferWorkerOptions
{
    public const string SectionName = "DiscountTransfers:Worker";

    public bool Enabled { get; set; } = true;

    public int ScanIntervalSeconds { get; set; } = 60;

    public TimeSpan ScanInterval => TimeSpan.FromSeconds(Math.Clamp(ScanIntervalSeconds, 5, 3600));
}

public sealed record DiscountTransferPrecheckCommand(
    string TenantCode,
    Guid CustomerId,
    string CompanyCode,
    string TransferorNationalId,
    string ReceiverNationalId,
    string Relationship,
    string SourcePlate,
    string TargetPlate,
    string TargetVehicleCategory,
    int TargetVehicleYear,
    long TargetVehicleValue,
    int TargetClaimCount);

public sealed record DiscountTransferCreateCommand(
    string TenantCode,
    Guid CustomerId,
    string CompanyCode,
    string TransferorNationalId,
    string ReceiverNationalId,
    string Relationship,
    string SourcePlate,
    string TargetPlate,
    string TargetVehicleCategory,
    int TargetVehicleYear,
    long TargetVehicleValue,
    int TargetClaimCount,
    bool LegalAccepted);

public enum DiscountTransferFailure
{
    None = 0,
    InvalidInput = 1,
    CompanyNotFound = 2,
    NotEligible = 3,
    ActiveRequestExists = 4,
    NotFound = 5,
    Disabled = 6,
}

public sealed record DiscountTransferPrecheckResult(
    DiscountTransferFailure Failure,
    string? ErrorCode,
    string? ErrorMessage,
    DiscountTransferEvaluation? Evaluation,
    DiscountTransferRuleSet? RuleSet)
{
    public bool Succeeded => Failure == DiscountTransferFailure.None && Evaluation is not null;

    public static DiscountTransferPrecheckResult Ok(
        DiscountTransferEvaluation evaluation,
        DiscountTransferRuleSet ruleSet) =>
        new(DiscountTransferFailure.None, null, null, evaluation, ruleSet);

    public static DiscountTransferPrecheckResult Fail(
        DiscountTransferFailure failure,
        string code,
        string message) =>
        new(failure, code, message, null, null);
}

public sealed record DiscountTransferCreateResult(
    DiscountTransferRequest? Request,
    DiscountTransferFailure Failure,
    string? ErrorCode,
    string? ErrorMessage,
    DiscountTransferEvaluation? Evaluation)
{
    public bool Succeeded => Request is not null && Failure == DiscountTransferFailure.None;

    public static DiscountTransferCreateResult Ok(DiscountTransferRequest request) =>
        new(request, DiscountTransferFailure.None, null, null, null);

    public static DiscountTransferCreateResult Fail(
        DiscountTransferFailure failure,
        string code,
        string message,
        DiscountTransferEvaluation? evaluation = null) =>
        new(null, failure, code, message, evaluation);
}

public sealed record TransferorDiscountRequest(
    string TenantCode,
    string NationalId,
    string SourcePlate);

/// <summary>Transferor discount inquiry (S1 VER-04 mock).</summary>
public interface ITransferorDiscountProvider
{
    Task<TransferorDiscountProfile?> GetAsync(
        TransferorDiscountRequest request,
        CancellationToken cancellationToken = default);
}

public sealed record RelationshipVerification(bool Verified, RelationshipVerificationMethod Method);

/// <summary>Verify transferor/recipient relationship (S2) S8 mock.</summary>
public interface IRelationshipVerifier
{
    Task<RelationshipVerification> VerifyAsync(
        string tenantCode,
        string transferorNationalId,
        string receiverNationalId,
        TransferRelationship relationship,
        CancellationToken cancellationToken = default);
}

/// <summary>Company rules for discount transfer (FR-DT-005) S11 RuleSet Editor.</summary>
public interface IDiscountTransferRuleProvider
{
    Task<DiscountTransferRuleSet?> GetAsync(string companyCode, CancellationToken cancellationToken = default);
}

public interface IDiscountTransferStore
{
    Task<long> NextRequestNumberAsync(string tenantCode, CancellationToken cancellationToken = default);

    /// <summary>Atomic add if an active request exists for the transferor false (FR-DT-011).</summary>
    Task<bool> TryAddAsync(DiscountTransferRequest request, CancellationToken cancellationToken = default);

    Task<DiscountTransferRequest?> FindAsync(
        string tenantCode,
        Guid requestId,
        CancellationToken cancellationToken = default);

    Task<DiscountTransferRequest?> FindActiveAsync(
        string tenantCode,
        string transferorNationalId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<DiscountTransferRequest>> ListForCustomerAsync(
        string tenantCode,
        Guid customerId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<DiscountTransferRequest>> ListForTenantAsync(
        string tenantCode,
        CancellationToken cancellationToken = default);

    /// <summary>Open requests whose deadline has passed expiration worker (FR-DT-012).</summary>
    Task<IReadOnlyList<DiscountTransferRequest>> ListOverdueAsync(
        DateTimeOffset now,
        CancellationToken cancellationToken = default);

    /// <summary>Persist changes; database implementation also checks version.</summary>
    Task SaveAsync(DiscountTransferRequest request, CancellationToken cancellationToken = default);
}

public interface IDiscountTransferService
{
    /// <summary>Precheck S1..S4 without creating a request.</summary>
    Task<DiscountTransferPrecheckResult> PrecheckAsync(
        DiscountTransferPrecheckCommand command,
        CancellationToken cancellationToken = default);

    /// <summary>Create request after successful precheck and explicit legal warning confirmation (FR-DT-014).</summary>
    Task<DiscountTransferCreateResult> CreateAsync(
        DiscountTransferCreateCommand command,
        CancellationToken cancellationToken = default);

    Task<DiscountTransferRequest?> GetAsync(
        string tenantCode,
        Guid customerId,
        Guid requestId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<DiscountTransferRequest>> ListAsync(
        string tenantCode,
        Guid customerId,
        CancellationToken cancellationToken = default);
}

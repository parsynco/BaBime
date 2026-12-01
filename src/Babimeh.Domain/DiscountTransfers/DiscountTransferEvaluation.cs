namespace Babimeh.Domain.DiscountTransfers;

/// <summary> precheck (FR-DT-006).</summary>
public sealed record DiscountValidationCheck(
    string Rule,
    bool Passed,
    string? Message = null,
    string? Method = null);

/// <summary> (S1) null.</summary>
public sealed record TransferorDiscountProfile(
    int DiscountPercent,
    int ClaimCount,
    int YearsWithoutClaim,
    bool HasPreviousTransfer,
    string VehicleCategory,
    int VehicleYear);

public sealed record DiscountTransferEvaluationInput(
    TransferRelationship Relationship,
    bool RelationshipVerified,
    RelationshipVerificationMethod VerificationMethod,
    string TargetVehicleCategory,
    int TargetVehicleYear,
    long TargetVehicleValue,
    int TargetClaimCount,
    int CurrentVehicleYear,
    TransferorDiscountProfile? Transferor,
    bool HasActiveRequest);

public sealed record DiscountTransferEvaluation(
    bool Eligible,
    int DiscountPercent,
    string? RejectionReasonCode,
    IReadOnlyList<DiscountValidationCheck> Checks)
{
    public DiscountValidationCheck? FailedCheck =>
        Checks.FirstOrDefault(check => !check.Passed);
}

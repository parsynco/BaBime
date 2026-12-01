namespace Babimeh.Domain.DiscountTransfers;

/// <summary> (.).</summary>
public enum TransferRelationship
{
    Self = 0,
    Spouse = 1,
    Parent = 2,
    Child = 3,

    /// <summary>FR-DT-008: transfer from a deceased owner to an heir.</summary>
    OwnerDeath = 4,
}

public enum RelationshipVerificationMethod
{
    None = 0,
    Api = 1,
    OcrManual = 2,
    Manual = 3,
}

/// <summary>
/// S11 RuleSet Editor S8
/// provider. snapshot (FR-DT-005).
/// </summary>
public sealed record DiscountTransferRuleSet(
    string Code,
    string CompanyCode,
    int Version,
    int DiscountMaxPercent,
    int MinVehicleYear,
    long MaxVehicleValue,
    int MaxVehicleAgeYears,
    bool RequireNoClaimOnTarget,
    IReadOnlySet<TransferRelationship> AllowedRelationships,
    IReadOnlyList<string> RequiredDocuments)
{
    public const int LegalDiscountCap = 70;
}

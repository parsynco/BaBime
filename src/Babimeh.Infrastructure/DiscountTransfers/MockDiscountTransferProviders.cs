using Babimeh.Application.DiscountTransfers;
using Babimeh.Domain.DiscountTransfers;
using Babimeh.Domain.Inquiries;

namespace Babimeh.Infrastructure.DiscountTransfers;

/// <summary>
/// mock (S1).:
///.
/// </summary>
public sealed class MockTransferorDiscountProvider : ITransferorDiscountProvider
{
    public Task<TransferorDiscountProfile?> GetAsync(
        TransferorDiscountRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var nationalId = InquiryInput.Digits(request.NationalId);
        if (nationalId.Length != 10)
        {
            return Task.FromResult<TransferorDiscountProfile?>(null);
        }

        if (nationalId[^1] == '0')
        {
            return Task.FromResult<TransferorDiscountProfile?>(null);
        }

        var hasClaims = nationalId[^1] == '8';
        var yearsWithoutClaim = hasClaims ? 1 : 5;
        var discount = Math.Min(
            DiscountTransferRuleSet.LegalDiscountCap,
            25 + (yearsWithoutClaim - 1) * 5);

        return Task.FromResult<TransferorDiscountProfile?>(
            new TransferorDiscountProfile(
                discount,
                ClaimCount: hasClaims ? 2 : 0,
                YearsWithoutClaim: yearsWithoutClaim,
                HasPreviousTransfer: nationalId[^1] == '9',
                VehicleCategory: "sedan",
                VehicleYear: 1395));
    }
}

/// <summary> mock (S2) S9 OCR/.</summary>
public sealed class MockRelationshipVerifier : IRelationshipVerifier
{
    public Task<RelationshipVerification> VerifyAsync(
        string tenantCode,
        string transferorNationalId,
        string receiverNationalId,
        TransferRelationship relationship,
        CancellationToken cancellationToken = default)
    {
        if (relationship == TransferRelationship.Self)
        {
            return Task.FromResult(new RelationshipVerification(true, RelationshipVerificationMethod.None));
        }

        // FR-DT-008: death certificates are checked from uploaded documents, not the civil registry API.
        if (relationship == TransferRelationship.OwnerDeath)
        {
            var heir = InquiryInput.Digits(receiverNationalId);
            return Task.FromResult(heir.Length == 10
                ? new RelationshipVerification(true, RelationshipVerificationMethod.OcrManual)
                : new RelationshipVerification(false, RelationshipVerificationMethod.None));
        }

        var receiver = InquiryInput.Digits(receiverNationalId);

        // « ».
        return Task.FromResult(receiver.Length == 10 && receiver[^1] == '7'
            ? new RelationshipVerification(false, RelationshipVerificationMethod.None)
            : new RelationshipVerification(true, RelationshipVerificationMethod.Api));
    }
}

/// <summary>
/// mock (FR-DT-005). () /
///.. S11 DB.
/// </summary>
public sealed class DefaultDiscountTransferRuleProvider : IDiscountTransferRuleProvider
{
    private static readonly IReadOnlySet<TransferRelationship> AllRelationships =
        new HashSet<TransferRelationship>(Enum.GetValues<TransferRelationship>());

    private static readonly DiscountTransferRuleSet Alborz = new(
        Code: "alborz-transfer",
        CompanyCode: "alborz",
        Version: 3,
        DiscountMaxPercent: 70,
        MinVehicleYear: 1390,
        MaxVehicleValue: 10_000_000_000,
        MaxVehicleAgeYears: 15,
        RequireNoClaimOnTarget: true,
        AllowedRelationships: AllRelationships,
        RequiredDocuments: ["birth_certificate", "national_id_card", "vehicle_card", "transfer_commitment"]);

    private static readonly DiscountTransferRuleSet Baseline = new(
        Code: "baseline-transfer",
        CompanyCode: "*",
        Version: 1,
        DiscountMaxPercent: 70,
        MinVehicleYear: 1380,
        MaxVehicleValue: 20_000_000_000,
        MaxVehicleAgeYears: 20,
        RequireNoClaimOnTarget: false,
        AllowedRelationships: AllRelationships,
        RequiredDocuments: ["national_id_card", "vehicle_card"]);

    private static readonly Dictionary<string, DiscountTransferRuleSet> Companies =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["alborz"] = Alborz,
            ["asia"] = Baseline with { CompanyCode = "asia", Code = "asia-transfer" },
            ["iran"] = Baseline with { CompanyCode = "iran", Code = "iran-transfer" },
        };

    public Task<DiscountTransferRuleSet?> GetAsync(
        string companyCode,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(
            Companies.TryGetValue((companyCode ?? string.Empty).Trim(), out var rules) ? rules : null);
}

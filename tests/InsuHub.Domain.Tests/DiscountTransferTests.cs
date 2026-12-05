using InsuHub.Domain.DiscountTransfers;

namespace InsuHub.Domain.Tests;

public sealed class DiscountTransferTests
{
    [Fact]
    public void EligibleTransferUsesTransferorDiscountCappedByRuleSet()
    {
        var result = Evaluate(transferor: Profile(discount: 45));

        Assert.True(result.Eligible);
        Assert.Equal(45, result.DiscountPercent);
        Assert.All(result.Checks, check => Assert.True(check.Passed));
        Assert.Null(result.RejectionReasonCode);
    }

    [Fact]
    public void LegalCapOfSeventyPercentIsAlwaysApplied()
    {
        var result = Evaluate(
            transferor: Profile(discount: 85),
            rules: Rules(discountMaxPercent: 90));

        Assert.True(result.Eligible);
        Assert.Equal(70, result.DiscountPercent);
    }

    [Fact]
    public void MissingTransferorDiscountRejectsWithStableRule()
    {
        var result = Evaluate(transferorMissing: true);

        Assert.False(result.Eligible);
        Assert.Equal("TRANSFEROR_DISCOUNT", result.RejectionReasonCode);
        Assert.Equal(DiscountTransferEvaluator.TransferorDiscountRule, result.FailedCheck!.Rule);
        Assert.Contains("سنهاب", result.FailedCheck.Message);
    }

    [Fact]
    public void RelationshipOutsideAllowedSetIsRejected()
    {
        var result = Evaluate(
            relationship: TransferRelationship.Spouse,
            relationshipVerified: true,
            rules: Rules(allowed: new HashSet<TransferRelationship> { TransferRelationship.Self }));

        Assert.False(result.Eligible);
        Assert.Equal("RELATIONSHIP", result.RejectionReasonCode);
    }

    [Fact]
    public void UnverifiedRelationshipIsRejectedWithReason()
    {
        var result = Evaluate(
            relationship: TransferRelationship.Parent,
            relationshipVerified: false);

        Assert.False(result.Eligible);
        Assert.Equal("RELATIONSHIP_VERIFIED", result.RejectionReasonCode);
        Assert.Contains("رابطه", result.FailedCheck!.Message);
    }

    [Theory]
    [InlineData("suv", 1395, 5_000_000_000, "SAME_VEHICLE_CATEGORY")]
    [InlineData("sedan", 1389, 5_000_000_000, "MIN_VEHICLE_YEAR")]
    [InlineData("sedan", 1395, 12_000_000_000, "MAX_VEHICLE_VALUE")]
    public void VehicleChecksRejectAccordingToRuleSet(
        string category,
        int year,
        long value,
        string expectedRule)
    {
        var result = Evaluate(targetCategory: category, targetYear: year, targetValue: value);

        Assert.False(result.Eligible);
        Assert.Equal(expectedRule, result.RejectionReasonCode);
        Assert.NotNull(result.FailedCheck!.Message);
    }

    [Fact]
    public void PreviousTransferBlocksRepeatedTransfer()
    {
        var result = Evaluate(transferor: Profile(hasPreviousTransfer: true));

        Assert.False(result.Eligible);
        Assert.Equal("NO_PREVIOUS_TRANSFER", result.RejectionReasonCode);
        Assert.Contains("ماده ۷", result.FailedCheck!.Message);
    }

    [Fact]
    public void TargetWithClaimsIsRejectedOnlyWhenRuleRequiresIt()
    {
        var required = Evaluate(targetClaims: 1, rules: Rules(requireNoClaim: true));
        var optional = Evaluate(targetClaims: 1, rules: Rules(requireNoClaim: false));

        Assert.False(required.Eligible);
        Assert.Equal("NO_CLAIMS_ON_TARGET", required.RejectionReasonCode);
        Assert.True(optional.Eligible);
    }

    [Fact]
    public void VehicleOlderThanAllowedAgeIsRejected()
    {
        //.
        var result = Evaluate(targetYear: 1391, rules: Rules(minYear: 1390, maxAge: 10));

        Assert.False(result.Eligible);
        Assert.Equal("MAX_VEHICLE_AGE", result.RejectionReasonCode);
        Assert.Contains("عمر خودرو", result.FailedCheck!.Message);
    }

    [Fact]
    public void ActiveRequestBlocksTransfer()
    {
        var result = Evaluate(hasActiveRequest: true);

        Assert.False(result.Eligible);
        Assert.Equal("NO_ACTIVE_REQUEST", result.RejectionReasonCode);
        Assert.Contains("درخواست انتقال فعال", result.FailedCheck!.Message);
    }

    [Fact]
    public void DomainRequestStartsPendingDocumentsAndIsActive()
    {
        var now = new DateTimeOffset(2026, 1, 1, 10, 0, 0, TimeSpan.Zero);
        var request = new DiscountTransferRequest(
            Guid.NewGuid(),
            4001,
            "demo-broker",
            Guid.NewGuid(),
            "alborz",
            "0087654321",
            "0012345679",
            TransferRelationship.Parent,
            true,
            RelationshipVerificationMethod.Api,
            "45b67890",
            "12b34567",
            "sedan",
            1395,
            8_500_000_000,
            0,
            45,
            45,
            "alborz-transfer",
            3,
            [],
            ["national_id_card"],
            now,
            now,
            now.AddDays(7));

        Assert.Equal(DiscountTransferStatus.PendingDocuments, request.Status);
        Assert.True(DiscountTransferRequest.IsActive(request.Status));
        Assert.Equal(now, request.LegalAcceptedAt);
        Assert.Equal(now.AddDays(7), request.ExpiresAt);
        Assert.Equal("discount_transfer.created", Assert.Single(request.Events).Type);
    }

    private static DiscountTransferEvaluation Evaluate(
        TransferorDiscountProfile? transferor = null,
        bool transferorMissing = false,
        TransferRelationship relationship = TransferRelationship.Self,
        bool relationshipVerified = true,
        string targetCategory = "sedan",
        int targetYear = 1395,
        long targetValue = 8_500_000_000,
        int targetClaims = 0,
        bool hasActiveRequest = false,
        DiscountTransferRuleSet? rules = null)
    {
        var input = new DiscountTransferEvaluationInput(
            relationship,
            relationshipVerified,
            RelationshipVerificationMethod.Api,
            targetCategory,
            targetYear,
            targetValue,
            targetClaims,
            CurrentVehicleYear: 1404,
            transferorMissing ? null : transferor ?? Profile(),
            hasActiveRequest);

        return DiscountTransferEvaluator.Evaluate(input, rules ?? Rules());
    }

    private static TransferorDiscountProfile Profile(
        int discount = 45,
        bool hasPreviousTransfer = false) =>
        new(discount, 0, 5, hasPreviousTransfer, "sedan", 1395);

    private static DiscountTransferRuleSet Rules(
        int discountMaxPercent = 70,
        int minYear = 1390,
        int maxAge = 15,
        bool requireNoClaim = true,
        IReadOnlySet<TransferRelationship>? allowed = null) =>
        new(
            "test-transfer",
            "alborz",
            1,
            discountMaxPercent,
            MinVehicleYear: minYear,
            MaxVehicleValue: 10_000_000_000,
            MaxVehicleAgeYears: maxAge,
            RequireNoClaimOnTarget: requireNoClaim,
            allowed ?? new HashSet<TransferRelationship>(Enum.GetValues<TransferRelationship>()),
            ["national_id_card"]);
}

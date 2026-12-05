using InsuHub.Domain.Inquiries;

namespace InsuHub.Domain.Tests;

public sealed class InquiryTests
{
    private static readonly InquiryInput SampleInput = InquiryInput.Create(
        "12ب345-67", "0012345678", "1990-05-12", "09120001111", "1234567890");

    private static VerificationServiceResult Identity(bool match = true) =>
        VerificationServiceResult.Success(
            VerificationServiceKind.Identity,
            "test",
            1,
            new Dictionary<string, string> { ["ownerMatch"] = match ? "true" : "false" });

    private static VerificationServiceResult Postal() =>
        VerificationServiceResult.Success(
            VerificationServiceKind.PostalCode,
            "test",
            1,
            new Dictionary<string, string> { ["deliverable"] = "true" });

    private static VerificationServiceResult History(bool hasClaims = false, int discount = 30) =>
        VerificationServiceResult.Success(
            VerificationServiceKind.InsuranceHistory,
            "test",
            1,
            new Dictionary<string, string>
            {
                ["hasClaims"] = hasClaims ? "true" : "false",
                ["noClaimDiscountPercent"] = discount.ToString(System.Globalization.CultureInfo.InvariantCulture),
            });

    [Fact]
    public void ApprovedWhenAllServicesSucceed()
    {
        var decision = InquiryDecisionEngine.Decide([Identity(), Postal(), History()]);

        Assert.Equal(InquiryDecisionOutcome.Approved, decision.Outcome);
        Assert.True(decision.CanContinueToQuotes);
        Assert.Equal(30, decision.NoClaimDiscountPercent);
        Assert.Contains(decision.Reasons, r => r.Code == InquiryDecisionEngine.ReadyCode);
    }

    [Fact]
    public void RejectedWhenIdentityServiceFails()
    {
        var decision = InquiryDecisionEngine.Decide(
        [
            VerificationServiceResult.Failed(VerificationServiceKind.Identity, "test", 1, "IDENTITY_NOT_FOUND", "یافت نشد"),
            Postal(),
            History(),
        ]);

        Assert.Equal(InquiryDecisionOutcome.Rejected, decision.Outcome);
        Assert.False(decision.CanContinueToQuotes);
        Assert.Contains(decision.Reasons, r => r.Code == InquiryDecisionEngine.IdentityFailedCode);
    }

    [Fact]
    public void PostalFailureAsksForCorrectionWithoutBlockingQuote()
    {
        var decision = InquiryDecisionEngine.Decide(
        [
            Identity(),
            VerificationServiceResult.Failed(VerificationServiceKind.PostalCode, "test", 1, "POSTAL_CODE_INVALID", "نامعتبر"),
            History(),
        ]);

        Assert.Equal(InquiryDecisionOutcome.NeedsCorrection, decision.Outcome);
        Assert.Contains(decision.Reasons, r => r.Code == InquiryDecisionEngine.PostalInvalidCode);
    }

    [Fact]
    public void HistoryUnavailableRefersToExpert()
    {
        var decision = InquiryDecisionEngine.Decide(
        [
            Identity(),
            Postal(),
            VerificationServiceResult.Failed(VerificationServiceKind.InsuranceHistory, "test", 1, "X", "خطا"),
        ]);

        Assert.Equal(InquiryDecisionOutcome.Referred, decision.Outcome);
        Assert.Contains(decision.Reasons, r => r.Code == InquiryDecisionEngine.HistoryUnavailableCode);
    }

    [Fact]
    public void OwnerMismatchRefersToExpert()
    {
        var decision = InquiryDecisionEngine.Decide([Identity(match: false), Postal(), History()]);

        Assert.Equal(InquiryDecisionOutcome.Referred, decision.Outcome);
        Assert.Contains(decision.Reasons, r => r.Code == InquiryDecisionEngine.IdentityMismatchCode);
    }

    [Fact]
    public void ClaimsZeroDiscountAndKeepsApproved()
    {
        var decision = InquiryDecisionEngine.Decide([Identity(), Postal(), History(hasClaims: true, discount: 0)]);

        Assert.Equal(InquiryDecisionOutcome.Approved, decision.Outcome);
        Assert.Equal(0, decision.NoClaimDiscountPercent);
        Assert.Contains(decision.Reasons, r => r.Code == InquiryDecisionEngine.HistoryClaimsCode);
    }

    [Fact]
    public void IdentityProviderOutageReturnsPendingProvider()
    {
        var decision = InquiryDecisionEngine.Decide(
        [
            VerificationServiceResult.Unavailable(VerificationServiceKind.Identity, "test", 1, "X", "down"),
            Postal(),
            History(),
        ]);

        Assert.Equal(InquiryDecisionOutcome.PendingProvider, decision.Outcome);
        Assert.True(decision.CanRetryLater);
        Assert.False(decision.CanContinueToQuotes);
        Assert.Contains(decision.Reasons, r => r.Code == InquiryDecisionEngine.IdentityUnavailableCode);
    }

    [Fact]
    public void PostalProviderOutageProceedsWithReview()
    {
        var decision = InquiryDecisionEngine.Decide(
        [
            Identity(),
            VerificationServiceResult.Unavailable(VerificationServiceKind.PostalCode, "test", 1, "X", "down"),
            History(),
        ]);

        Assert.Equal(InquiryDecisionOutcome.Referred, decision.Outcome);
        Assert.Contains(decision.Reasons, r => r.Code == InquiryDecisionEngine.PostalUnavailableCode);
    }

    [Fact]
    public void HistoryProviderOutageContinuesWithoutDiscount()
    {
        var decision = InquiryDecisionEngine.Decide(
        [
            Identity(),
            Postal(),
            VerificationServiceResult.Unavailable(VerificationServiceKind.InsuranceHistory, "test", 1, "X", "down"),
        ]);

        Assert.Equal(InquiryDecisionOutcome.Approved, decision.Outcome);
        Assert.Equal(0, decision.NoClaimDiscountPercent);
        Assert.Contains(decision.Reasons, r => r.Code == InquiryDecisionEngine.HistoryDegradedCode);
    }

    [Fact]
    public void DiscountIsCappedAtSeventyPercent()
    {
        var decision = InquiryDecisionEngine.Decide([Identity(), Postal(), History(discount: 95)]);

        Assert.Equal(70, decision.NoClaimDiscountPercent);
    }

    [Fact]
    public void WorstOutcomeWinsWhenMultipleProblems()
    {
        var decision = InquiryDecisionEngine.Decide(
        [
            VerificationServiceResult.Failed(VerificationServiceKind.Identity, "test", 1, "E", "خطا"),
            VerificationServiceResult.Failed(VerificationServiceKind.PostalCode, "test", 1, "E", "خطا"),
            VerificationServiceResult.Failed(VerificationServiceKind.InsuranceHistory, "test", 1, "E", "خطا"),
        ]);

        Assert.Equal(InquiryDecisionOutcome.Rejected, decision.Outcome);
        Assert.Equal(3, decision.Reasons.Count);
    }

    [Fact]
    public void InquiryStaysRunningUntilEveryServiceSettles()
    {
        var inquiry = new Inquiry(Guid.NewGuid(), "demo-broker", Guid.NewGuid(), SampleInput);

        inquiry.Record(Identity());
        inquiry.Record(Postal());
        Assert.False(inquiry.TryComplete());
        Assert.Equal(InquiryStatus.Running, inquiry.Status);

        inquiry.Record(History());
        Assert.True(inquiry.TryComplete());
        Assert.Equal(InquiryStatus.Completed, inquiry.Status);
        Assert.NotNull(inquiry.Decision);
        Assert.False(inquiry.TryComplete());
    }

    [Theory]
    [InlineData("12ب34567", "12ب34567")]
    [InlineData("۱۲ ب ۳۴۵ - ۶۷", "12ب34567")]
    [InlineData(null, "")]
    public void PlateIsNormalized(string? input, string expected) =>
        Assert.Equal(expected, InquiryInput.NormalizePlate(input));

    [Theory]
    [InlineData("12ب34567", "۱۲ب۳۴۵-۶۷")]
    [InlineData("۱۲ ب ۳۴۵ - ۶۷", "۱۲ب۳۴۵-۶۷")]
    [InlineData(null, "")]
    public void PlateIsFormattedForDisplay(string? input, string expected) =>
        Assert.Equal(expected, InquiryInput.FormatPlate(input));

    [Theory]
    [InlineData("۰۹۱۲۰۰۰۱۱۱۱", "09120001111")]
    [InlineData("0912-000-1111", "09120001111")]
    public void DigitsAreNormalizedToLatin(string input, string expected) =>
        Assert.Equal(expected, InquiryInput.Digits(input));

    [Theory]
    [InlineData("1990-05-12", true)]
    [InlineData("1990/05/12", true)]
    [InlineData("1990-13-45", false)]
    [InlineData("", false)]
    public void BirthDateRequiresIsoGregorian(string input, bool expected) =>
        Assert.Equal(expected, InquiryInput.ParseBirthDate(input) != DateOnly.MinValue);

    [Fact]
    public void ValidatorAcceptsCompleteInput() =>
        Assert.Empty(InquiryInputValidator.Validate(SampleInput));

    [Fact]
    public void ValidatorReportsEveryInvalidField()
    {
        var errors = InquiryInputValidator.Validate(new InquiryInput("12", "123", DateOnly.MinValue, "12345", "999"));

        Assert.Equal(5, errors.Count);
    }
}

using InsuHub.Domain.Pricing;

namespace InsuHub.Domain.Tests;

/// <summary>
/// Golden Tests. + / (FR-QUOTE-002/008).
/// </summary>
public sealed class PricingTests
{
    private const long Base = 40_000_000;

    public static TheoryData<decimal, long, long> GoldenCases => new()
    {
        { 0m, 2_000_000, 42_000_000 },   // +
        { 50m, 0, 20_000_000 },          // (+ ×)
        { 70m, 0, 12_000_000 },          //
        { 25m, 0, 30_000_000 },          //
        { 45m, 0, 22_000_000 },          //
        { 85m, 0, 12_000_000 },          // →
    };

    [Theory]
    [MemberData(nameof(GoldenCases))]
    public void GoldenTableMatchesSpec(decimal discountPercent, long extras, long expectedTotal)
    {
        var breakdown = PremiumCalculator.Calculate(Base, PricingRuleSet.Baseline, discountPercent, extrasAmount: extras);

        Assert.Equal(expectedTotal, breakdown.TotalAmount);
        Assert.Equal(breakdown.TotalAmount, breakdown.ComponentsSum);
    }

    [Fact]
    public void DiscountIsCappedAtLegalSeventyPercent()
    {
        var generous = new PricingRuleSet("generous", 1, MaxDiscountPercent: 90m);

        var breakdown = PremiumCalculator.Calculate(Base, generous, requestedDiscountPercent: 80m);

        Assert.Equal(70m, breakdown.DiscountPercent);
        Assert.Equal(28_000_000, breakdown.DiscountAmount);
        Assert.Equal(12_000_000, breakdown.TotalAmount);
    }

    [Fact]
    public void NegativeDiscountIsTreatedAsZero()
    {
        var breakdown = PremiumCalculator.Calculate(Base, PricingRuleSet.Baseline, requestedDiscountPercent: -10m);

        Assert.Equal(0m, breakdown.DiscountPercent);
        Assert.Equal(Base, breakdown.TotalAmount);
    }

    [Fact]
    public void ClaimPenaltyIncreasesPremium()
    {
        var breakdown = PremiumCalculator.Calculate(
            Base,
            PricingRuleSet.Baseline,
            requestedDiscountPercent: 0m,
            claimPenaltyPercent: 10m);

        Assert.Equal(4_000_000, breakdown.PenaltyAmount);
        Assert.Equal(44_000_000, breakdown.TotalAmount);
    }

    [Fact]
    public void RoundingAdjustmentKeepsComponentsEqualToTotal()
    {
        var breakdown = PremiumCalculator.Calculate(1_234_567, PricingRuleSet.Baseline, 0m);

        Assert.Equal(1_235_000, breakdown.TotalAmount);
        Assert.Equal(433, breakdown.RoundingAdjustment);
        Assert.Equal(breakdown.TotalAmount, breakdown.ComponentsSum);
    }

    [Fact]
    public void LeviesAreAddedFromRuleSet()
    {
        var rules = new PricingRuleSet("levies", 2, DefaultLeviesAmount: 1_500_000);

        var breakdown = PremiumCalculator.Calculate(Base, rules, 50m);

        Assert.Equal(1_500_000, breakdown.LeviesAmount);
        Assert.Equal(21_500_000, breakdown.TotalAmount);
        Assert.Equal(breakdown.TotalAmount, breakdown.ComponentsSum);
    }

    [Fact]
    public void PercentIsRoundedHalfUpWithoutFloatingPointDrift()
    {
        var breakdown = PremiumCalculator.Calculate(40_000_000, PricingRuleSet.Baseline, 33.333m);

        Assert.Equal(13_333_200, breakdown.DiscountAmount);
        Assert.Equal(33.33m, breakdown.DiscountPercent);
        Assert.Equal(26_667_000, breakdown.TotalAmount);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void InvalidPremiumBaseIsRejected(int baseAmount)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            PremiumCalculator.Calculate(baseAmount, PricingRuleSet.Baseline, 0m));
    }

    [Fact]
    public void QuoteExpiresAfterValidUntil()
    {
        var now = DateTimeOffset.Parse("2026-01-01T10:00:00Z", System.Globalization.CultureInfo.InvariantCulture);
        var quote = new Quote(
            Guid.NewGuid(),
            "demo-broker",
            Guid.NewGuid(),
            Guid.NewGuid(),
            "asia",
            "بیمه آسیا",
            new QuoteProductQuery("demo-broker", 1404, VehicleGroup.Sedan, CoverageLimit.Standard),
            PremiumCalculator.Calculate(Base, PricingRuleSet.Baseline, 0m),
            "baseline-1404",
            1,
            now,
            now.AddMinutes(15),
            10m);

        Assert.True(quote.IsPayableAt(now.AddMinutes(14)));
        quote.Expire(now.AddMinutes(16));
        Assert.Equal(QuoteStatus.Expired, quote.Status);
        Assert.False(quote.IsPayableAt(now.AddMinutes(16)));
    }
}

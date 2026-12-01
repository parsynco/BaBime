namespace Babimeh.Domain.Pricing;

/// <summary>
/// (FR-QUOTE-002). (bigint)
/// + <see cref="TotalAmount"/> (FR-QUOTE-008).
/// </summary>
public sealed record PremiumBreakdown(
    long PremiumBase,
    decimal DiscountPercent,
    long DiscountAmount,
    long PenaltyAmount,
    long ExtrasAmount,
    long LeviesAmount,
    long RoundingAdjustment,
    long TotalAmount)
{
    public long ComponentsSum =>
        PremiumBase - DiscountAmount + PenaltyAmount + ExtrasAmount + LeviesAmount + RoundingAdjustment;
}

/// <summary> (.).</summary>
public static class PremiumCalculator
{
    public static PremiumBreakdown Calculate(
        long premiumBase,
        PricingRuleSet ruleSet,
        decimal requestedDiscountPercent,
        decimal claimPenaltyPercent = 0m,
        long extrasAmount = 0,
        long? leviesAmount = null)
    {
        ArgumentNullException.ThrowIfNull(ruleSet);
        ruleSet.Validated();

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(premiumBase);
        ArgumentOutOfRangeException.ThrowIfNegative(extrasAmount);
        var levies = leviesAmount ?? ruleSet.DefaultLeviesAmount;
        ArgumentOutOfRangeException.ThrowIfNegative(levies);

        var discountPercent = Math.Clamp(requestedDiscountPercent, 0m, EffectiveDiscountCap(ruleSet));
        var penaltyPercent = Math.Clamp(claimPenaltyPercent, 0m, 100m);

        var discountAmount = RoundHalfUp(premiumBase * discountPercent / 100m);
        var penaltyAmount = RoundHalfUp(premiumBase * penaltyPercent / 100m);

        var payable = premiumBase - discountAmount + penaltyAmount + extrasAmount + levies;
        var total = RoundToUnit(payable, ruleSet.RoundingUnit);

        return new PremiumBreakdown(
            premiumBase,
            RoundPercent(discountPercent),
            discountAmount,
            penaltyAmount,
            extrasAmount,
            levies,
            total - payable,
            total);
    }

    public static decimal EffectiveDiscountCap(PricingRuleSet ruleSet) =>
        Math.Min(ruleSet.MaxDiscountPercent, PricingRuleSet.LegalDiscountCapPercent);

    /// <summary> <see cref="MidpointRounding.AwayFromZero"/> decimal (float).</summary>
    public static long RoundHalfUp(decimal value) =>
        (long)decimal.Round(value, 0, MidpointRounding.AwayFromZero);

    /// <summary> (.).</summary>
    public static long RoundToUnit(long amount, long unit)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(unit);

        var ratio = (decimal)amount / unit;
        return (long)(decimal.Round(ratio, 0, MidpointRounding.AwayFromZero) * unit);
    }

    private static decimal RoundPercent(decimal value) => decimal.Round(value, 2, MidpointRounding.AwayFromZero);
}

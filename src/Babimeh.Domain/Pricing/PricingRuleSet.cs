namespace Babimeh.Domain.Pricing;

/// <summary>
/// ().
/// Quote / RuleSet.
/// </summary>
public sealed record PricingRuleSet(
    string Code,
    int Version,
    long RoundingUnit = 1_000,
    decimal MaxDiscountPercent = 70m,
    long DefaultLeviesAmount = 0)
{
    public const decimal LegalDiscountCapPercent = 70m;

    public static PricingRuleSet Baseline { get; } =
        new("baseline-1404", Version: 1);

    public PricingRuleSet Validated()
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(RoundingUnit);
        ArgumentOutOfRangeException.ThrowIfNegative(MaxDiscountPercent);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(MaxDiscountPercent, 100m);
        ArgumentOutOfRangeException.ThrowIfNegative(DefaultLeviesAmount);
        return this;
    }
}

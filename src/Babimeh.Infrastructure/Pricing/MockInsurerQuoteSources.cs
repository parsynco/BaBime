using Babimeh.Application.Pricing;
using Babimeh.Domain.Pricing;

namespace Babimeh.Infrastructure.Pricing;

/// <summary>
/// mock S4.
/// <see cref="IInsurerQuoteSource"/>.
/// </summary>
public sealed class MockInsurerQuoteSource(
    string companyCode,
    string companyName,
    Guid tariffId,
    long premiumBase,
    decimal maxDiscountPercent,
    decimal commissionPercent,
    bool offersProduct = true) : IInsurerQuoteSource
{
    public string CompanyCode { get; } = companyCode;

    public string CompanyName { get; } = companyName;

    public Task<InsurerTariff?> GetTariffAsync(QuoteProductQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (!offersProduct)
        {
            return Task.FromResult<InsurerTariff?>(null);
        }

        // mock /
        //.
        if (query.VehicleGroup != VehicleGroup.Sedan || query.CoverageLimit != CoverageLimit.Standard)
        {
            return Task.FromResult<InsurerTariff?>(null);
        }

        return Task.FromResult<InsurerTariff?>(
            new InsurerTariff(tariffId, premiumBase, maxDiscountPercent, commissionPercent));
    }

    public static IReadOnlyList<IInsurerQuoteSource> CreateDefaults() =>
    [
        new MockInsurerQuoteSource(
            "asia",
            "بیمه آسیا",
            Guid.Parse("11111111-1111-1111-1111-111111111111"),
            premiumBase: 40_000_000,
            maxDiscountPercent: 60m,
            commissionPercent: 10m),
        new MockInsurerQuoteSource(
            "iran",
            "بیمه ایران",
            Guid.Parse("22222222-2222-2222-2222-222222222222"),
            premiumBase: 39_200_000,
            maxDiscountPercent: 70m,
            commissionPercent: 8m),
        new MockInsurerQuoteSource(
            "alborz",
            "بیمه البرز",
            Guid.Parse("33333333-3333-3333-3333-333333333333"),
            premiumBase: 42_500_000,
            maxDiscountPercent: 70m,
            commissionPercent: 12m),
        //: excluded.
        new MockInsurerQuoteSource(
            "sina",
            "بیمه سینا",
            Guid.Parse("44444444-4444-4444-4444-444444444444"),
            premiumBase: 41_000_000,
            maxDiscountPercent: 70m,
            commissionPercent: 9m,
            offersProduct: false),
    ];
}

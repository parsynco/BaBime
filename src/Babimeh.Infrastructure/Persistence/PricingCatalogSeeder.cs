using Babimeh.Domain.Pricing;
using Babimeh.Infrastructure.Pricing;
using Microsoft.EntityFrameworkCore;

namespace Babimeh.Infrastructure.Persistence;

/// <summary>
///: mock RuleSet.
///.
/// </summary>
public static class PricingCatalogSeeder
{
    public static async Task SeedAsync(
        BabimehDbContext context,
        TimeProvider timeProvider,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(timeProvider);

        var now = timeProvider.GetUtcNow();

        if (!await context.InsuranceCompanies.AnyAsync(cancellationToken).ConfigureAwait(false))
        {
            foreach (var source in MockInsurerQuoteSource.CreateDefaults())
            {
                context.InsuranceCompanies.Add(InsuranceCompany.Create(
                    source.CompanyCode,
                    source.CompanyName,
                    "third_party,body",
                    isActive: true,
                    createdAt: now));
            }
        }

        var baseline = PricingRuleSet.Baseline;
        if (!await context.RuleSetVersions
                .AnyAsync(version => version.Code == baseline.Code, cancellationToken)
                .ConfigureAwait(false))
        {
            context.RuleSetVersions.Add(RuleSetVersion.Create(
                baseline.Code,
                baseline.Version,
                baseline.RoundingUnit,
                baseline.MaxDiscountPercent,
                baseline.DefaultLeviesAmount,
                isActive: true,
                createdAt: now));
        }

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

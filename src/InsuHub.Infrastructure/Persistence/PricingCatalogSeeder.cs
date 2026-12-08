using InsuHub.Domain.Pricing;
using InsuHub.Infrastructure.Pricing;
using Microsoft.EntityFrameworkCore;

namespace InsuHub.Infrastructure.Persistence;

/// <summary>
///: mock RuleSet.
/// </summary>
public static class PricingCatalogSeeder
{
    public static async Task SeedAsync(
        InsuHubDbContext context,
        TimeProvider timeProvider,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(timeProvider);

        var now = timeProvider.GetUtcNow();

        // Upsert all licensed Iranian insurance companies (complete profile).
        foreach (var seed in InsuranceCompanySeedData.All)
        {
            var existing = await context.InsuranceCompanies
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync(c => c.Code == seed.Code, cancellationToken)
                .ConfigureAwait(false);

            var logoPath = $"/images/companies/{seed.Code}{seed.LogoExtension}";
            if (existing is null)
            {
                context.InsuranceCompanies.Add(InsuranceCompanySeedData.ToCompany(seed, now, logoPath));
            }
            else
            {
                existing.Update(
                    seed.Name,
                    seed.Products,
                    logoPath,
                    logoPath,
                    seed.FoundedYear,
                    seed.BranchCount,
                    seed.UserStars,
                    seed.InsuranceTypes);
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

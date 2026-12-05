using InsuHub.Application.Auditing;
using InsuHub.Application.Common;
using InsuHub.Application.Pricing;
using InsuHub.Infrastructure.Auditing;
using InsuHub.Infrastructure.Pricing;

namespace InsuHub.Api.IntegrationTests;

/// <summary>FR-ADM-003/004/005: RuleSet Dry Run.</summary>
public sealed class PlatformCatalogTests
{
    private static readonly CatalogActor Actor = new(Guid.NewGuid(), "admin@insuhub.local");
    private static readonly DateOnly Today = new(2026, 11, 29);

    [Fact]
    public async Task CompanyCatalogRejectsDuplicateAndPersistsStatusChange()
    {
        var fixture = CreateFixture();

        Assert.True((await fixture.Service.CreateCompanyAsync(
            Actor, "test-co", "بیمه آزمون", "third_party", null, active: true)).Succeeded);

        var duplicate = await fixture.Service.CreateCompanyAsync(
            Actor, "test-co", "تکراری", "third_party", null, active: true);
        Assert.False(duplicate.Succeeded);
        Assert.Equal("COMPANY_EXISTS", duplicate.ErrorCode);

        Assert.True((await fixture.Service.UpdateCompanyAsync(
            Actor, "test-co", "بیمه آزمون", "third_party", null, active: false)).Succeeded);

        var listed = (await fixture.Service.ListCompaniesAsync())
            .Single(company => company.Code == "test-co");
        Assert.False(listed.IsActive);

        // mock.
        Assert.Contains(await fixture.Companies.ListAsync(), company => company.Code == "asia" && company.IsActive);

        var actions = (await fixture.Audit.RecentAsync(50)).Select(record => record.Action).ToArray();
        Assert.Contains("catalog.company_created", actions);
        Assert.Contains("catalog.company_updated", actions);
    }

    [Fact]
    public async Task TariffVersionsActivateOneAtATime()
    {
        var fixture = CreateFixture();

        Assert.True((await fixture.Service.CreateTariffAsync(
            Actor, "asia", "third_party", 1404, 40_000_000, 60m, 10m, Today)).Succeeded);
        Assert.True((await fixture.Service.CreateTariffAsync(
            Actor, "asia", "third_party", 1404, 45_000_000, 50m, 12m, Today)).Succeeded);

        var active = await fixture.Tariffs.FindActiveAsync("asia", "third_party", 1404, Today);
        Assert.NotNull(active);
        Assert.Equal(2, active.Version);
        Assert.Equal(45_000_000, active.PremiumBase);

        var all = await fixture.Tariffs.ListAsync();
        Assert.Single(all, tariff => tariff.IsActive);
        var first = all.Single(tariff => tariff.Version == 1);

        Assert.True(await fixture.Tariffs.SetActiveAsync(first.Id, true));
        var reactivated = await fixture.Tariffs.FindActiveAsync("asia", "third_party", 1404, Today);
        Assert.NotNull(reactivated);
        Assert.Equal(1, reactivated.Version);
        Assert.Equal(40_000_000, reactivated.PremiumBase);
    }

    [Fact]
    public async Task RuleSetVersionsDriveDryRunAndGuardLastActive()
    {
        var fixture = CreateFixture();

        Assert.True((await fixture.Service.CreateRuleSetVersionAsync(
            Actor, "baseline-1404", roundingUnit: 1_000, maxDiscountPercent: 60m, defaultLeviesAmount: 100_000)).Succeeded);

        var active = await fixture.Service.GetActiveRuleSetAsync();
        Assert.Equal(2, active.Version);
        Assert.Equal(1_000, active.RoundingUnit);
        Assert.Equal(60m, active.MaxDiscountPercent);

        var old = await fixture.RuleSets.FindAsync("baseline-1404", 1);
        Assert.NotNull(old);
        Assert.False(old.IsActive);

        //.
        var lastActive = await fixture.Service.SetRuleSetActiveAsync(Actor, "baseline-1404", 2, active: false);
        Assert.False(lastActive.Succeeded);
        Assert.Equal("RULESET_LAST_ACTIVE", lastActive.ErrorCode);

        var dryRun = await fixture.Service.DryRunAsync(new DryRunCommand(
            "baseline-1404",
            RuleSetVersion: 2,
            PremiumBase: 40_000_000,
            DiscountPercent: 90m,
            ClaimPenaltyPercent: 10m,
            ExtrasAmount: 500_000,
            LeviesAmount: null));

        Assert.True(dryRun.Succeeded, dryRun.ErrorMessage);
        var breakdown = dryRun.Breakdown!;
        Assert.Equal(60m, breakdown.DiscountPercent);
        Assert.Equal(24_000_000, breakdown.DiscountAmount);
        Assert.Equal(4_000_000, breakdown.PenaltyAmount);
        Assert.Equal(100_000, breakdown.LeviesAmount);
        Assert.Equal(20_600_000, breakdown.TotalAmount);
        Assert.Equal(breakdown.TotalAmount, breakdown.ComponentsSum);

        var actions = (await fixture.Audit.RecentAsync(50)).Select(record => record.Action).ToArray();
        Assert.Contains("catalog.ruleset_created", actions);
    }

    private static CatalogFixture CreateFixture()
    {
        var time = new FixedTimeProvider(new DateTimeOffset(2026, 11, 29, 8, 0, 0, TimeSpan.Zero));
        var companies = new InMemoryInsuranceCompanyStore(time);
        var tariffs = new InMemoryTariffStore();
        var ruleSets = new InMemoryRuleSetStore(time);
        var audit = new InMemoryAuditLog(
            new InMemoryAuditStore(),
            new MutableTenantContext { IsPlatformAdmin = true });

        return new CatalogFixture(
            new PlatformCatalogService(companies, tariffs, ruleSets, audit),
            companies,
            tariffs,
            ruleSets,
            audit);
    }

    private sealed record CatalogFixture(
        IPlatformCatalogService Service,
        IInsuranceCompanyStore Companies,
        ITariffStore Tariffs,
        IRuleSetStore RuleSets,
        IAuditLog Audit);

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class MutableTenantContext : ITenantContext
    {
        public bool IsAuthenticated => true;

        public string? TenantCode => null;

        public Guid? UserId => null;

        public bool IsPlatformAdmin { get; set; }
    }
}

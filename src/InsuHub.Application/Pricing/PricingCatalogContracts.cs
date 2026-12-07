using InsuHub.Domain.Pricing;

namespace InsuHub.Application.Pricing;

/// <summary>Global insurance company catalog; independent of tenant (FR-ADM-003).</summary>
public interface IInsuranceCompanyStore
{
    Task<IReadOnlyList<InsuranceCompany>> ListAsync(CancellationToken cancellationToken = default);

    Task<InsuranceCompany?> FindAsync(string code, CancellationToken cancellationToken = default);

    Task AddAsync(InsuranceCompany company, CancellationToken cancellationToken = default);

    Task<bool> UpdateAsync(InsuranceCompany company, CancellationToken cancellationToken = default);

    Task<bool> DeleteAsync(string code, CancellationToken cancellationToken = default);
}

/// <summary>Global insurance type catalog store.</summary>
public interface IInsuranceTypeStore
{
    Task<IReadOnlyList<InsuranceType>> ListAsync(CancellationToken cancellationToken = default);

    Task<InsuranceType?> FindAsync(string code, CancellationToken cancellationToken = default);

    Task AddAsync(InsuranceType insuranceType, CancellationToken cancellationToken = default);

    Task<bool> UpdateAsync(InsuranceType insuranceType, CancellationToken cancellationToken = default);

    Task<bool> DeleteAsync(string code, CancellationToken cancellationToken = default);
}

/// <summary>Versioned tariffs per company/product/year (FR-ADM-004).</summary>
public interface ITariffStore
{
    Task<IReadOnlyList<Tariff>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>Active version valid at given date; null means catalog has no tariff.</summary>
    Task<Tariff?> FindActiveAsync(
        string companyCode,
        string productCode,
        int year,
        DateOnly asOf,
        CancellationToken cancellationToken = default);

    Task<int> NextVersionAsync(
        string companyCode,
        string productCode,
        int year,
        CancellationToken cancellationToken = default);

    /// <summary>Insert new version and activate it; previous versions for same key are deactivated.</summary>
    Task AddActiveAsync(Tariff tariff, CancellationToken cancellationToken = default);

    Task<bool> SetActiveAsync(Guid id, bool active, CancellationToken cancellationToken = default);
}

/// <summary>RuleSet versions while preserving old versions (FR-ADM-005).</summary>
public interface IRuleSetStore
{
    Task<IReadOnlyList<RuleSetVersion>> ListAsync(CancellationToken cancellationToken = default);

    Task<RuleSetVersion?> FindAsync(string code, int version, CancellationToken cancellationToken = default);

    Task<RuleSetVersion?> FindActiveAsync(string code, CancellationToken cancellationToken = default);

    Task<int> NextVersionAsync(string code, CancellationToken cancellationToken = default);

    /// <summary>Insert new version and activate it; only one active version remains per code.</summary>
    Task AddActiveAsync(RuleSetVersion version, CancellationToken cancellationToken = default);

    Task<bool> SetActiveAsync(
        string code,
        int version,
        bool active,
        CancellationToken cancellationToken = default);

    Task<int> ActiveCountAsync(string code, CancellationToken cancellationToken = default);
}

public sealed record CatalogActor(Guid Id, string? Email);

public sealed record CatalogResult(bool Succeeded, string? ErrorCode, string? ErrorMessage)
{
    public static CatalogResult Ok() => new(true, null, null);

    public static CatalogResult Fail(string code, string message) => new(false, code, message);
}

public sealed record DryRunCommand(
    string RuleSetCode,
    int? RuleSetVersion,
    long PremiumBase,
    decimal DiscountPercent,
    decimal ClaimPenaltyPercent,
    long ExtrasAmount,
    long? LeviesAmount);

public sealed record DryRunResult(
    bool Succeeded,
    string? ErrorCode,
    string? ErrorMessage,
    PricingRuleSet? RuleSet,
    PremiumBreakdown? Breakdown);

/// <summary>
/// Platform catalog management: companies, tariffs, and RuleSets with audit (FR-ADM-003/004/005).
/// </summary>
public interface IPlatformCatalogService
{
    Task<IReadOnlyList<InsuranceCompany>> ListCompaniesAsync(CancellationToken cancellationToken = default);

    Task<CatalogResult> CreateCompanyAsync(
        CatalogActor actor,
        string code,
        string name,
        string products,
        string? logoUrl,
        bool active,
        string? imageLogoUrl = null,
        int? foundedYear = null,
        int? branchCount = null,
        int? userStars = null,
        string? insuranceTypes = null,
        CancellationToken cancellationToken = default);

    Task<CatalogResult> UpdateCompanyAsync(
        CatalogActor actor,
        string code,
        string name,
        string products,
        string? logoUrl,
        bool active,
        string? imageLogoUrl = null,
        int? foundedYear = null,
        int? branchCount = null,
        int? userStars = null,
        string? insuranceTypes = null,
        CancellationToken cancellationToken = default);

    Task<CatalogResult> DeleteCompanyAsync(
        CatalogActor actor,
        string code,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Tariff>> ListTariffsAsync(CancellationToken cancellationToken = default);

    Task<CatalogResult> CreateTariffAsync(
        CatalogActor actor,
        string companyCode,
        string productCode,
        int year,
        long premiumBase,
        decimal maxDiscountPercent,
        decimal commissionPercent,
        DateOnly effectiveFrom,
        CancellationToken cancellationToken = default);

    Task<CatalogResult> SetTariffActiveAsync(
        CatalogActor actor,
        Guid id,
        bool active,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<RuleSetVersion>> ListRuleSetsAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<InsuranceType>> ListInsuranceTypesAsync(CancellationToken cancellationToken = default);

    Task<CatalogResult> CreateInsuranceTypeAsync(
        CatalogActor actor,
        string code,
        string name,
        bool active,
        CancellationToken cancellationToken = default);

    Task<CatalogResult> UpdateInsuranceTypeAsync(
        CatalogActor actor,
        string code,
        string name,
        bool active,
        CancellationToken cancellationToken = default);

    Task<CatalogResult> DeleteInsuranceTypeAsync(
        CatalogActor actor,
        string code,
        CancellationToken cancellationToken = default);

    Task<CatalogResult> CreateRuleSetVersionAsync(
        CatalogActor actor,
        string code,
        long roundingUnit,
        decimal maxDiscountPercent,
        long defaultLeviesAmount,
        CancellationToken cancellationToken = default);

    Task<CatalogResult> SetRuleSetActiveAsync(
        CatalogActor actor,
        string code,
        int version,
        bool active,
        CancellationToken cancellationToken = default);

    Task<DryRunResult> DryRunAsync(DryRunCommand command, CancellationToken cancellationToken = default);

    /// <summary>Active RuleSet for new pricing; baseline if no active version exists.</summary>
    Task<PricingRuleSet> GetActiveRuleSetAsync(
        string code = "baseline-1404",
        CancellationToken cancellationToken = default);
}

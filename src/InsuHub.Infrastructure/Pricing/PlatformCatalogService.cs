using InsuHub.Application.Auditing;
using InsuHub.Application.Pricing;
using InsuHub.Domain.Pricing;

namespace InsuHub.Infrastructure.Pricing;

/// <summary>
/// (FR-ADM-003/004/005). Domain
/// Audit.
/// </summary>
public sealed class PlatformCatalogService(
    IInsuranceCompanyStore companies,
    ITariffStore tariffs,
    IRuleSetStore ruleSets,
    IAuditLog audit,
    IInsuranceTypeStore? insuranceTypes = null) : IPlatformCatalogService
{
    private readonly IInsuranceTypeStore _insuranceTypes = insuranceTypes ?? new InMemoryInsuranceTypeStore(TimeProvider.System);

    private const string ProductCode = "third_party";
    private const string BaselineCode = "baseline-1404";

    public Task<IReadOnlyList<InsuranceCompany>> ListCompaniesAsync(
        CancellationToken cancellationToken = default) =>
        companies.ListAsync(cancellationToken);

    public async Task<CatalogResult> CreateCompanyAsync(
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
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);

        InsuranceCompany company;
        try
        {
            company = InsuranceCompany.Create(code, name, products, logoUrl, active, imageLogoUrl: imageLogoUrl, foundedYear: foundedYear, branchCount: branchCount, userStars: userStars, insuranceTypes: insuranceTypes);
        }
        catch (Exception ex) when (ex is ArgumentException or ArgumentOutOfRangeException)
        {
            return Invalid(ex.Message);
        }

        if (await companies.FindAsync(company.Code, cancellationToken).ConfigureAwait(false) is not null)
        {
            return CatalogResult.Fail("COMPANY_EXISTS", "شرکتی با این کد قبلاً ثبت شده است.");
        }

        await companies.AddAsync(company, cancellationToken).ConfigureAwait(false);
        await AuditAsync(
            "catalog.company_created",
            $"شرکت بیمه «{company.Name}» ({company.Code}) به کاتالوگ اضافه شد.",
            actor,
            "insurance_company",
            company.Code,
            cancellationToken).ConfigureAwait(false);

        return CatalogResult.Ok();
    }

    public async Task<CatalogResult> UpdateCompanyAsync(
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
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);

        InsuranceCompany? company;
        try
        {
            company = await companies.FindAsync(code, cancellationToken).ConfigureAwait(false);
        }
        catch (ArgumentException ex)
        {
            return Invalid(ex.Message);
        }

        if (company is null)
        {
            return CatalogResult.Fail("COMPANY_NOT_FOUND", "شرکت بیمه یافت نشد.");
        }

        try
        {
            company.Update(name, products, logoUrl, imageLogoUrl, foundedYear, branchCount, userStars, insuranceTypes);
            company.SetActive(active);
        }
        catch (Exception ex) when (ex is ArgumentException or ArgumentOutOfRangeException)
        {
            return Invalid(ex.Message);
        }

        if (!await companies.UpdateAsync(company, cancellationToken).ConfigureAwait(false))
        {
            return CatalogResult.Fail("COMPANY_NOT_FOUND", "شرکت بیمه یافت نشد.");
        }

        await AuditAsync(
            "catalog.company_updated",
            $"اطلاعات شرکت «{company.Name}» ({company.Code}) به‌روزرسانی شد؛ وضعیت: {(company.IsActive ? "فعال" : "غیرفعال")}.",
            actor,
            "insurance_company",
            company.Code,
            cancellationToken).ConfigureAwait(false);

        return CatalogResult.Ok();
    }

    public async Task<CatalogResult> DeleteCompanyAsync(
        CatalogActor actor,
        string code,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);

        InsuranceCompany? company;
        try
        {
            company = await companies.FindAsync(code, cancellationToken).ConfigureAwait(false);
        }
        catch (ArgumentException ex)
        {
            return Invalid(ex.Message);
        }

        if (company is null)
        {
            return CatalogResult.Fail("COMPANY_NOT_FOUND", "شرکت بیمه یافت نشد.");
        }

        if (!await companies.DeleteAsync(company.Code, cancellationToken).ConfigureAwait(false))
        {
            return CatalogResult.Fail("COMPANY_NOT_FOUND", "شرکت بیمه یافت نشد.");
        }

        await AuditAsync(
            "catalog.company_deleted",
            $"شرکت بیمه «{company.Name}» ({company.Code}) حذف شد.",
            actor,
            "insurance_company",
            company.Code,
            cancellationToken).ConfigureAwait(false);

        return CatalogResult.Ok();
    }

    public async Task<IReadOnlyList<Tariff>> ListTariffsAsync(
        CancellationToken cancellationToken = default)
    {
        var all = await tariffs.ListAsync(cancellationToken).ConfigureAwait(false);
        return all
            .OrderBy(tariff => tariff.CompanyCode, StringComparer.Ordinal)
            .ThenByDescending(tariff => tariff.Year)
            .ThenBy(tariff => tariff.ProductCode, StringComparer.Ordinal)
            .ThenByDescending(tariff => tariff.Version)
            .ToArray();
    }

    public async Task<CatalogResult> CreateTariffAsync(
        CatalogActor actor,
        string companyCode,
        string productCode,
        int year,
        long premiumBase,
        decimal maxDiscountPercent,
        decimal commissionPercent,
        DateOnly effectiveFrom,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);

        var company = await companies.FindAsync(companyCode, cancellationToken).ConfigureAwait(false);
        if (company is null)
        {
            return CatalogResult.Fail("COMPANY_NOT_FOUND", "ابتدا شرکت بیمه را در کاتالوگ ثبت کنید.");
        }

        var product = string.IsNullOrWhiteSpace(productCode) ? ProductCode : productCode;
        try
        {
            var version = await tariffs
                .NextVersionAsync(company.Code, product, year, cancellationToken)
                .ConfigureAwait(false);

            var tariff = Tariff.Create(
                company.Code,
                product,
                year,
                version,
                premiumBase,
                maxDiscountPercent,
                commissionPercent,
                effectiveFrom,
                isActive: true);

            await tariffs.AddActiveAsync(tariff, cancellationToken).ConfigureAwait(false);

            await AuditAsync(
                "catalog.tariff_created",
                $"تعرفه {year} شرکت «{company.Name}» نسخه {version} فعال شد (پایه {premiumBase:N0} ریال).",
                actor,
                "tariff",
                tariff.Id.ToString(),
                cancellationToken).ConfigureAwait(false);

            return CatalogResult.Ok();
        }
        catch (Exception ex) when (ex is ArgumentException or ArgumentOutOfRangeException)
        {
            return Invalid(ex.Message);
        }
    }

    public async Task<CatalogResult> SetTariffActiveAsync(
        CatalogActor actor,
        Guid id,
        bool active,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);

        if (!await tariffs.SetActiveAsync(id, active, cancellationToken).ConfigureAwait(false))
        {
            return CatalogResult.Fail("TARIFF_NOT_FOUND", "تعرفه یافت نشد.");
        }

        await AuditAsync(
            "catalog.tariff_status_changed",
            $"وضعیت تعرفه {id} به {(active ? "فعال" : "غیرفعال")} تغییر کرد.",
            actor,
            "tariff",
            id.ToString(),
            cancellationToken).ConfigureAwait(false);

        return CatalogResult.Ok();
    }

    public Task<IReadOnlyList<RuleSetVersion>> ListRuleSetsAsync(
        CancellationToken cancellationToken = default) =>
        ruleSets.ListAsync(cancellationToken);

    public async Task<CatalogResult> CreateRuleSetVersionAsync(
        CatalogActor actor,
        string code,
        long roundingUnit,
        decimal maxDiscountPercent,
        long defaultLeviesAmount,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);

        try
        {
            var normalized = RuleSetVersion.NormalizeCode(code);
            var version = await ruleSets.NextVersionAsync(normalized, cancellationToken).ConfigureAwait(false);
            var ruleSet = RuleSetVersion.Create(
                normalized,
                version,
                roundingUnit,
                maxDiscountPercent,
                defaultLeviesAmount,
                isActive: true);

            await ruleSets.AddActiveAsync(ruleSet, cancellationToken).ConfigureAwait(false);

            await AuditAsync(
                "catalog.ruleset_created",
                $"RuleSet «{normalized}» نسخه {version} فعال شد (گرد کردن {roundingUnit:N0}، سقف تخفیف {maxDiscountPercent}%).",
                actor,
                "ruleset",
                $"{normalized}:{version}",
                cancellationToken).ConfigureAwait(false);

            return CatalogResult.Ok();
        }
        catch (Exception ex) when (ex is ArgumentException or ArgumentOutOfRangeException)
        {
            return Invalid(ex.Message);
        }
    }

    public async Task<CatalogResult> SetRuleSetActiveAsync(
        CatalogActor actor,
        string code,
        int version,
        bool active,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);

        var ruleSet = await ruleSets.FindAsync(code, version, cancellationToken).ConfigureAwait(false);
        if (ruleSet is null)
        {
            return CatalogResult.Fail("RULESET_NOT_FOUND", "نسخه RuleSet یافت نشد.");
        }

        if (!active
            && ruleSet.IsActive
            && await ruleSets.ActiveCountAsync(ruleSet.Code, cancellationToken).ConfigureAwait(false) <= 1)
        {
            return CatalogResult.Fail(
                "RULESET_LAST_ACTIVE",
                "غیرفعال‌کردن تنها نسخه فعال مجاز نیست؛ ابتدا نسخه جدید را فعال کنید.");
        }

        if (!await ruleSets
                .SetActiveAsync(ruleSet.Code, ruleSet.Version, active, cancellationToken)
                .ConfigureAwait(false))
        {
            return CatalogResult.Fail("RULESET_NOT_FOUND", "نسخه RuleSet یافت نشد.");
        }

        await AuditAsync(
            "catalog.ruleset_status_changed",
            $"وضعیت RuleSet «{ruleSet.Code}» نسخه {ruleSet.Version} به {(active ? "فعال" : "غیرفعال")} تغییر کرد.",
            actor,
            "ruleset",
            $"{ruleSet.Code}:{ruleSet.Version}",
            cancellationToken).ConfigureAwait(false);

        return CatalogResult.Ok();
    }

    public Task<IReadOnlyList<InsuranceType>> ListInsuranceTypesAsync(
        CancellationToken cancellationToken = default) =>
        _insuranceTypes.ListAsync(cancellationToken);

    public async Task<CatalogResult> CreateInsuranceTypeAsync(
        CatalogActor actor,
        string code,
        string name,
        bool active,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);

        InsuranceType type;
        try
        {
            type = InsuranceType.Create(code, name, active);
        }
        catch (Exception ex) when (ex is ArgumentException or ArgumentOutOfRangeException)
        {
            return Invalid(ex.Message);
        }

        if (await _insuranceTypes.FindAsync(type.Code, cancellationToken).ConfigureAwait(false) is not null)
        {
            return CatalogResult.Fail("INSURANCE_TYPE_EXISTS", "نوع بیمه‌ای با این کد قبلاً ثبت شده است.");
        }

        await _insuranceTypes.AddAsync(type, cancellationToken).ConfigureAwait(false);
        await AuditAsync(
            "catalog.insurance_type_created",
            $"نوع بیمه «{type.Name}» ({type.Code}) ثبت شد.",
            actor,
            "insurance_type",
            type.Code,
            cancellationToken).ConfigureAwait(false);

        return CatalogResult.Ok();
    }

    public async Task<CatalogResult> UpdateInsuranceTypeAsync(
        CatalogActor actor,
        string code,
        string name,
        bool active,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);

        var existing = await _insuranceTypes.FindAsync(code, cancellationToken).ConfigureAwait(false);
        if (existing is null)
        {
            return CatalogResult.Fail("INSURANCE_TYPE_NOT_FOUND", "نوع بیمه یافت نشد.");
        }

        try
        {
            existing.Update(name);
            existing.SetActive(active);
        }
        catch (Exception ex) when (ex is ArgumentException or ArgumentOutOfRangeException)
        {
            return Invalid(ex.Message);
        }

        if (!await _insuranceTypes.UpdateAsync(existing, cancellationToken).ConfigureAwait(false))
        {
            return CatalogResult.Fail("INSURANCE_TYPE_NOT_FOUND", "نوع بیمه یافت نشد.");
        }

        await AuditAsync(
            "catalog.insurance_type_updated",
            $"نوع بیمه «{existing.Name}» ({existing.Code}) به‌روزرسانی شد.",
            actor,
            "insurance_type",
            existing.Code,
            cancellationToken).ConfigureAwait(false);

        return CatalogResult.Ok();
    }

    public async Task<CatalogResult> DeleteInsuranceTypeAsync(
        CatalogActor actor,
        string code,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);

        var existing = await _insuranceTypes.FindAsync(code, cancellationToken).ConfigureAwait(false);
        if (existing is null)
        {
            return CatalogResult.Fail("INSURANCE_TYPE_NOT_FOUND", "نوع بیمه یافت نشد.");
        }

        if (!await _insuranceTypes.DeleteAsync(code, cancellationToken).ConfigureAwait(false))
        {
            return CatalogResult.Fail("INSURANCE_TYPE_NOT_FOUND", "نوع بیمه یافت نشد.");
        }

        await AuditAsync(
            "catalog.insurance_type_deleted",
            $"نوع بیمه «{existing.Name}» ({existing.Code}) حذف شد.",
            actor,
            "insurance_type",
            existing.Code,
            cancellationToken).ConfigureAwait(false);

        return CatalogResult.Ok();
    }

    public async Task<DryRunResult> DryRunAsync(
        DryRunCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        RuleSetVersion? version;
        try
        {
            var code = RuleSetVersion.NormalizeCode(command.RuleSetCode);
            version = command.RuleSetVersion is { } number
                ? await ruleSets.FindAsync(code, number, cancellationToken).ConfigureAwait(false)
                : await ruleSets.FindActiveAsync(code, cancellationToken).ConfigureAwait(false);
        }
        catch (ArgumentException)
        {
            return DryRunFailed("RULESET_INVALID", "کد RuleSet معتبر نیست.");
        }

        if (version is null)
        {
            return DryRunFailed("RULESET_NOT_FOUND", "نسخه RuleSet انتخاب‌شده یافت نشد.");
        }

        var ruleSet = version.ToRuleSet();
        try
        {
            var breakdown = PremiumCalculator.Calculate(
                command.PremiumBase,
                ruleSet,
                command.DiscountPercent,
                command.ClaimPenaltyPercent,
                command.ExtrasAmount,
                command.LeviesAmount);

            return new DryRunResult(true, null, null, ruleSet, breakdown);
        }
        catch (Exception ex) when (ex is ArgumentException or ArgumentOutOfRangeException)
        {
            return DryRunFailed("DRYRUN_INPUT_INVALID", "ورودی محاسبه نامعتبر است؛ مبلغ پایه، درصدها و اجزا را بررسی کنید.");
        }
    }

    public async Task<PricingRuleSet> GetActiveRuleSetAsync(
        string code = BaselineCode,
        CancellationToken cancellationToken = default)
    {
        var version = await ruleSets.FindActiveAsync(code, cancellationToken).ConfigureAwait(false);
        return version?.ToRuleSet() ?? PricingRuleSet.Baseline;
    }

    private Task AuditAsync(
        string action,
        string summary,
        CatalogActor actor,
        string entityType,
        string entityId,
        CancellationToken cancellationToken) =>
        audit.RecordAsync(
            new AuditEntry(
                action,
                summary,
                ActorId: actor.Id,
                ActorEmail: actor.Email,
                EntityType: entityType,
                EntityId: entityId),
            cancellationToken);

    private static CatalogResult Invalid(string message) =>
        CatalogResult.Fail(
            "CATALOG_INPUT_INVALID",
            string.IsNullOrWhiteSpace(message)
                ? "ورودی نامعتبر است."
                : "ورودی نامعتبر است؛ کد، نام و مقدارهای عددی را بررسی کنید.");

    private static DryRunResult DryRunFailed(string code, string message) =>
        new(false, code, message, null, null);
}

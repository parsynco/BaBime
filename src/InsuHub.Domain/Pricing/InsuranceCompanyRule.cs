namespace InsuHub.Domain.Pricing;

/// <summary>
/// Rules and calculation parameters for a specific insurance company + insurance type.
/// Stored both as typed columns (common parameters) and as a JSON parameter bag +
/// a coefficient vector (JSON array of doubles) so future calculation engines
/// (premium, discount, commission, risk scoring) can consume them uniformly.
/// </summary>
public sealed class InsuranceCompanyRule
{
    private InsuranceCompanyRule()
    {
    }

    public Guid Id { get; private set; }

    /// <summary>Company code (FK to insurance_companies.code).</summary>
    public string CompanyCode { get; private set; } = string.Empty;

    /// <summary>Insurance type code (FK to insurance_types.code), e.g. third_party, body.</summary>
    public string InsuranceTypeCode { get; private set; } = string.Empty;

    /// <summary>Stable rule code, e.g. "third_party_premium_base".</summary>
    public string RuleCode { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public string? Description { get; private set; }

    public int Version { get; private set; }

    /// <summary>Identifies the calculation formula the engine should apply.</summary>
    public string FormulaCode { get; private set; } = string.Empty;

    /// <summary>Free-form JSON bag of rule parameters (portable across DBs).</summary>
    public string ParametersJson { get; private set; } = "{}";

    /// <summary>
    /// Coefficient vector as a JSON array of doubles, e.g. [basePremium, discountRate, commissionRate, riskFactor].
    /// Used by future mathematical/calculation engines and (optionally) vector search.
    /// </summary>
    public string? CoefficientVectorJson { get; private set; }

    public long? PremiumBase { get; private set; }

    public decimal? MaxDiscountPercent { get; private set; }

    public decimal? CommissionPercent { get; private set; }

    public long? DefaultLeviesAmount { get; private set; }

    public DateOnly? EffectiveFrom { get; private set; }

    public DateOnly? EffectiveTo { get; private set; }

    public bool IsActive { get; private set; }

    public bool IsDeleted { get; private set; }

    public DateTimeOffset? DeletedAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static InsuranceCompanyRule Create(
        string companyCode,
        string insuranceTypeCode,
        string ruleCode,
        string name,
        string formulaCode,
        string? parametersJson = null,
        string? coefficientVectorJson = null,
        string? description = null,
        int version = 1,
        long? premiumBase = null,
        decimal? maxDiscountPercent = null,
        decimal? commissionPercent = null,
        long? defaultLeviesAmount = null,
        DateOnly? effectiveFrom = null,
        DateOnly? effectiveTo = null,
        bool isActive = true,
        DateTimeOffset? createdAt = null)
    {
        var now = createdAt ?? DateTimeOffset.UtcNow;
        var normalizedCompany = InsuranceCompany.NormalizeCode(companyCode);
        var normalizedType = InsuranceType.NormalizeCode(insuranceTypeCode);
        var normalizedRuleCode = NormalizeCode(ruleCode);
        var normalizedName = NormalizeName(name);
        var normalizedFormula = NormalizeCode(formulaCode);

        return new InsuranceCompanyRule
        {
            Id = Guid.NewGuid(),
            CompanyCode = normalizedCompany,
            InsuranceTypeCode = normalizedType,
            RuleCode = normalizedRuleCode,
            Name = normalizedName,
            Description = NormalizeOptional(description, 2000),
            Version = version < 1 ? 1 : version,
            FormulaCode = normalizedFormula,
            ParametersJson = NormalizeJson(parametersJson),
            CoefficientVectorJson = NormalizeOptional(coefficientVectorJson, 4000),
            PremiumBase = premiumBase is < 0 ? null : premiumBase,
            MaxDiscountPercent = NormalizePercent(maxDiscountPercent),
            CommissionPercent = NormalizePercent(commissionPercent),
            DefaultLeviesAmount = defaultLeviesAmount is < 0 ? null : defaultLeviesAmount,
            EffectiveFrom = effectiveFrom,
            EffectiveTo = effectiveTo,
            IsActive = isActive,
            CreatedAt = now,
            UpdatedAt = now,
        };
    }

    public void Update(
        string name,
        string formulaCode,
        string? parametersJson,
        string? coefficientVectorJson,
        string? description,
        int version,
        long? premiumBase,
        decimal? maxDiscountPercent,
        decimal? commissionPercent,
        long? defaultLeviesAmount,
        DateOnly? effectiveFrom,
        DateOnly? effectiveTo)
    {
        Name = NormalizeName(name);
        FormulaCode = NormalizeCode(formulaCode);
        Description = NormalizeOptional(description, 2000);
        Version = version < 1 ? 1 : version;
        ParametersJson = NormalizeJson(parametersJson);
        CoefficientVectorJson = NormalizeOptional(coefficientVectorJson, 4000);
        PremiumBase = premiumBase is < 0 ? null : premiumBase;
        MaxDiscountPercent = NormalizePercent(maxDiscountPercent);
        CommissionPercent = NormalizePercent(commissionPercent);
        DefaultLeviesAmount = defaultLeviesAmount is < 0 ? null : defaultLeviesAmount;
        EffectiveFrom = effectiveFrom;
        EffectiveTo = effectiveTo;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void SetActive(bool active)
    {
        IsActive = active;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void MarkDeleted()
    {
        if (IsDeleted)
        {
            return;
        }

        IsDeleted = true;
        IsActive = false;
        DeletedAt = DateTimeOffset.UtcNow;
        UpdatedAt = DeletedAt.Value;
    }

    public static string NormalizeCode(string? code)
    {
        var normalized = (code ?? string.Empty).Trim().ToLowerInvariant();
        if (normalized.Length is < 2 or > 60
            || !normalized.All(character => char.IsAsciiLetterOrDigit(character) || character == '-' || character == '_' || character == '.'))
        {
            throw new ArgumentException("Code must be 2-60 lowercase letters, digits, dashes, underscores or dots.", nameof(code));
        }

        return normalized;
    }

    private static string NormalizeName(string? name)
    {
        var normalized = (name ?? string.Empty).Trim();
        if (normalized.Length is < 2 or > 200)
        {
            throw new ArgumentException("Name must be 2-200 characters.", nameof(name));
        }

        return normalized;
    }

    private static string? NormalizeOptional(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var normalized = value.Trim();
        return normalized.Length > maxLength ? normalized[..maxLength] : normalized;
    }

    private static string NormalizeJson(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "{}";
        }

        var normalized = value.Trim();
        return normalized.Length > 8000 ? normalized[..8000] : normalized;
    }

    private static decimal? NormalizePercent(decimal? value)
    {
        if (value is null)
        {
            return null;
        }

        if (value < 0m || value > 100m)
        {
            return null;
        }

        return value;
    }
}
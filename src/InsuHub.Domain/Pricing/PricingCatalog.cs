namespace InsuHub.Domain.Pricing;

/// <summary>
/// (FR-ADM-003)
/// tenant..
/// </summary>
public sealed class InsuranceCompany
{
    private InsuranceCompany()
    {
    }

    public string Code { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    /// <summary> third_party.</summary>
    public string Products { get; private set; } = string.Empty;

        public string? LogoUrl { get; private set; }

    /// <summary>Logo image URL (image-logo) displayed in company showcase.</summary>
    public string? ImageLogoUrl { get; private set; }

    /// <summary>Comma-separated insurance type codes this company offers.</summary>
    public string? InsuranceTypes { get; private set; }

    /// <summary>Founded year in Shamsi calendar.</summary>
    public int? FoundedYear { get; private set; }

    /// <summary>Branch count across Iran.</summary>
    public int? BranchCount { get; private set; }

    /// <summary>User rating in stars (0-5).</summary>
    public int? UserStars { get; private set; }

    public bool IsActive { get; private set; }

    public bool IsDeleted { get; private set; }

    public DateTimeOffset? DeletedAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static InsuranceCompany Create(
        string code,
        string name,
        string products,
        string? logoUrl = null,
        bool isActive = true,
        DateTimeOffset? createdAt = null,
        string? imageLogoUrl = null,
        int? foundedYear = null,
        int? branchCount = null,
        int? userStars = null,
        string? insuranceTypes = null)
    {
        var now = createdAt ?? DateTimeOffset.UtcNow;

        return new InsuranceCompany
        {
            Code = NormalizeCode(code),
            Name = NormalizeName(name),
            Products = NormalizeProducts(products),
            LogoUrl = NormalizeLogo(logoUrl),
            ImageLogoUrl = NormalizeLogo(imageLogoUrl),
            FoundedYear = NormalizeFoundedYear(foundedYear),
            BranchCount = NormalizeBranchCount(branchCount),
            UserStars = NormalizeUserStars(userStars),
            InsuranceTypes = NormalizeInsuranceTypes(insuranceTypes),
            IsActive = isActive,
            CreatedAt = now,
            UpdatedAt = now,
        };
    }

    public void Update(
        string name,
        string products,
        string? logoUrl,
        string? imageLogoUrl = null,
        int? foundedYear = null,
        int? branchCount = null,
        int? userStars = null,
        string? insuranceTypes = null)
    {
        Name = NormalizeName(name);
        Products = NormalizeProducts(products);
        LogoUrl = NormalizeLogo(logoUrl);
        ImageLogoUrl = NormalizeLogo(imageLogoUrl);
        FoundedYear = NormalizeFoundedYear(foundedYear);
        BranchCount = NormalizeBranchCount(branchCount);
        UserStars = NormalizeUserStars(userStars);
        InsuranceTypes = NormalizeInsuranceTypes(insuranceTypes);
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

    public bool Offers(string productCode) =>
        ProductList.Contains(NormalizeProductCode(productCode), StringComparer.Ordinal);

    public bool OffersInsuranceType(string insuranceTypeCode) =>
        InsuranceTypeList.Contains((insuranceTypeCode ?? string.Empty).Trim(), StringComparer.Ordinal);

    public IReadOnlyList<string> ProductList =>
        Products.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public IReadOnlyList<string> InsuranceTypeList =>
        (InsuranceTypes ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public static string NormalizeCode(string? code)
    {
        var normalized = (code ?? string.Empty).Trim().ToLowerInvariant();
        if (normalized.Length is < 2 or > 40
            || !normalized.All(character => char.IsAsciiLetterOrDigit(character) || character == '-'))
        {
            throw new ArgumentException("Company code must be 2-40 lowercase letters, digits or dashes.", nameof(code));
        }

        return normalized;
    }

    private static string NormalizeName(string? name)
    {
        var normalized = (name ?? string.Empty).Trim();
        if (normalized.Length is < 2 or > 200)
        {
            throw new ArgumentException("Company name must be 2-200 characters.", nameof(name));
        }

        return normalized;
    }

    private static string NormalizeProducts(string? products)
    {
        var list = (products ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(NormalizeProductCode)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();

        return list.Length == 0 ? "third_party" : string.Join(',', list);
    }

    private static string NormalizeProductCode(string? productCode)
    {
        var normalized = (productCode ?? string.Empty).Trim().ToLowerInvariant();
        if (normalized.Length is < 2 or > 40
            || !normalized.All(character => char.IsAsciiLetterOrDigit(character) || character == '_'))
        {
            throw new ArgumentException("Product code is invalid.", nameof(productCode));
        }

        return normalized;
    }

    private static string? NormalizeLogo(string? logoUrl)
    {
        var normalized = (logoUrl ?? string.Empty).Trim();
        if (normalized.Length == 0)
        {
            return null;
        }

        // Allow absolute http(s) URLs or local static paths (e.g. /images/partners/iran.png).
        if (normalized.StartsWith('/'))
        {
            return normalized.Length > 500 ? normalized[..500] : normalized;
        }

        if (!Uri.TryCreate(normalized, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
        {
            throw new ArgumentException("Logo must be an absolute http(s) URL or a site-relative path.", nameof(logoUrl));
        }

        return normalized.Length > 500 ? normalized[..500] : normalized;
    }

    private static int? NormalizeFoundedYear(int? year)
    {
        if (year is null or 0)
        {
            return null;
        }

        if (year is < 1200 or > 1600)
        {
            throw new ArgumentOutOfRangeException(nameof(year), "Founded year must be a valid Shamsi year.");
        }

        return year;
    }

    private static int? NormalizeBranchCount(int? count)
    {
        if (count is null)
        {
            return null;
        }

        if (count < 0 || count > 100000)
        {
            throw new ArgumentOutOfRangeException(nameof(count), "Branch count is out of range.");
        }

        return count;
    }

    private static string? NormalizeInsuranceTypes(string? insuranceTypes)
    {
        if (string.IsNullOrWhiteSpace(insuranceTypes))
        {
            return null;
        }

        var list = insuranceTypes
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(value => value.Trim())
            .Where(value => value.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        if (list.Length == 0)
        {
            return null;
        }

        var joined = string.Join(',', list);
        return joined.Length > 500 ? joined[..500] : joined;
    }

    private static int? NormalizeUserStars(int? stars)
    {
        if (stars is null)
        {
            return null;
        }

        if (stars is < 0 or > 5)
        {
            throw new ArgumentOutOfRangeException(nameof(stars), "User stars must be between 0 and 5.");
        }

        return stars;
    }
}

/// <summary>
/// / (FR-ADM-004). snapshot
///
/// </summary>
public sealed class Tariff
{
    private Tariff()
    {
    }

    public Guid Id { get; private set; }

    public string CompanyCode { get; private set; } = string.Empty;

    public string ProductCode { get; private set; } = string.Empty;

    public int Year { get; private set; }

    public int Version { get; private set; }

    public long PremiumBase { get; private set; }

    public decimal MaxDiscountPercent { get; private set; }

    public decimal CommissionPercent { get; private set; }

    public DateOnly EffectiveFrom { get; private set; }

    public bool IsActive { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static Tariff Create(
        string companyCode,
        string productCode,
        int year,
        int version,
        long premiumBase,
        decimal maxDiscountPercent,
        decimal commissionPercent,
        DateOnly effectiveFrom,
        bool isActive,
        DateTimeOffset? createdAt = null)
    {
        if (year is < 1300 or > 1500)
        {
            throw new ArgumentOutOfRangeException(nameof(year), "Tariff year is out of range.");
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(version, 1);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(premiumBase);
        ArgumentOutOfRangeException.ThrowIfNegative(maxDiscountPercent);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maxDiscountPercent, 100m);
        ArgumentOutOfRangeException.ThrowIfNegative(commissionPercent);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(commissionPercent, 100m);

        var product = (productCode ?? string.Empty).Trim().ToLowerInvariant();
        if (product.Length is < 2 or > 40)
        {
            throw new ArgumentException("Product code is invalid.", nameof(productCode));
        }

        return new Tariff
        {
            Id = Guid.NewGuid(),
            CompanyCode = InsuranceCompany.NormalizeCode(companyCode),
            ProductCode = product,
            Year = year,
            Version = version,
            PremiumBase = premiumBase,
            MaxDiscountPercent = maxDiscountPercent,
            CommissionPercent = commissionPercent,
            EffectiveFrom = effectiveFrom,
            IsActive = isActive,
            CreatedAt = createdAt ?? DateTimeOffset.UtcNow,
        };
    }

    public void SetActive(bool active) => IsActive = active;
}

/// <summary>
/// RuleSet (FR-ADM-005) Quote
/// </summary>
public sealed class RuleSetVersion
{
    private RuleSetVersion()
    {
    }

    public string Code { get; private set; } = string.Empty;

    public int Version { get; private set; }

    public long RoundingUnit { get; private set; }

    public decimal MaxDiscountPercent { get; private set; }

    public long DefaultLeviesAmount { get; private set; }

    public bool IsActive { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static RuleSetVersion Create(
        string code,
        int version,
        long roundingUnit,
        decimal maxDiscountPercent,
        long defaultLeviesAmount,
        bool isActive,
        DateTimeOffset? createdAt = null)
    {
        var normalizedCode = NormalizeCode(code);
        ArgumentOutOfRangeException.ThrowIfLessThan(version, 1);

        var ruleSet = new PricingRuleSet(
            normalizedCode,
            version,
            roundingUnit,
            maxDiscountPercent,
            defaultLeviesAmount).Validated();

        return new RuleSetVersion
        {
            Code = ruleSet.Code,
            Version = ruleSet.Version,
            RoundingUnit = ruleSet.RoundingUnit,
            MaxDiscountPercent = ruleSet.MaxDiscountPercent,
            DefaultLeviesAmount = ruleSet.DefaultLeviesAmount,
            IsActive = isActive,
            CreatedAt = createdAt ?? DateTimeOffset.UtcNow,
        };
    }

    public PricingRuleSet ToRuleSet() =>
        new(Code, Version, RoundingUnit, MaxDiscountPercent, DefaultLeviesAmount);

    public void SetActive(bool active) => IsActive = active;

    public static string NormalizeCode(string? code)
    {
        var normalized = (code ?? string.Empty).Trim().ToLowerInvariant();
        if (normalized.Length is < 2 or > 60
            || !normalized.All(character => char.IsAsciiLetterOrDigit(character) || character == '-'))
        {
            throw new ArgumentException("RuleSet code is invalid.", nameof(code));
        }

        return normalized;
    }
}

/// <summary>Global insurance type catalog; superadmin-managed (e.g. third_party, body).</summary>
public sealed class InsuranceType
{
    private InsuranceType()
    {
    }

    public string Code { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public bool IsActive { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static InsuranceType Create(
        string code,
        string name,
        bool isActive = true,
        DateTimeOffset? createdAt = null)
    {
        var now = createdAt ?? DateTimeOffset.UtcNow;

        return new InsuranceType
        {
            Code = NormalizeCode(code),
            Name = NormalizeName(name),
            IsActive = isActive,
            CreatedAt = now,
            UpdatedAt = now,
        };
    }

    public void Update(string name)
    {
        Name = NormalizeName(name);
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void SetActive(bool active)
    {
        IsActive = active;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public static string NormalizeCode(string? code)
    {
        var normalized = (code ?? string.Empty).Trim().ToLowerInvariant();
        if (normalized.Length is < 2 or > 40
            || !normalized.All(character => char.IsAsciiLetterOrDigit(character) || character == '_' || character == '-'))
        {
            throw new ArgumentException("Insurance type code must be 2-40 lowercase letters, digits, dashes or underscores.", nameof(code));
        }

        return normalized;
    }

    private static string NormalizeName(string? name)
    {
        var normalized = (name ?? string.Empty).Trim();
        if (normalized.Length is < 2 or > 200)
        {
            throw new ArgumentException("Insurance type name must be 2-200 characters.", nameof(name));
        }

        return normalized;
    }
}

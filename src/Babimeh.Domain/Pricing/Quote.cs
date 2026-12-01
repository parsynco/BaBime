namespace Babimeh.Domain.Pricing;

public enum QuoteStatus
{
    Active = 0,
    Expired = 1,
    Consumed = 2,
    Void = 3,
}

/// <summary>
/// snapshot RuleSet/Tariff (FR-QUOTE-004)
/// (FR-QUOTE-003).
/// </summary>
public sealed class Quote
{
    public Quote(
        Guid id,
        string tenantCode,
        Guid inquiryId,
        Guid tariffId,
        string companyCode,
        string companyName,
        QuoteProductQuery product,
        PremiumBreakdown breakdown,
        string ruleSetCode,
        int ruleSetVersion,
        DateTimeOffset createdAt,
        DateTimeOffset validUntil,
        decimal commissionPercent)
    {
        if (string.IsNullOrWhiteSpace(companyCode)) throw new ArgumentException("Company code is required.", nameof(companyCode));
        if (validUntil <= createdAt)
        {
            throw new ArgumentOutOfRangeException(nameof(validUntil), "Quote must expire after it was created.");
        }

        Id = id;
        TenantCode = tenantCode;
        InquiryId = inquiryId;
        TariffId = tariffId;
        CompanyCode = companyCode;
        CompanyName = companyName;
        Product = product;
        Breakdown = breakdown;
        RuleSetCode = ruleSetCode;
        RuleSetVersion = ruleSetVersion;
        CreatedAt = createdAt;
        ValidUntil = validUntil;
        CommissionPercent = commissionPercent;
        Status = QuoteStatus.Active;
    }

    public Guid Id { get; }
    public string TenantCode { get; }
    public Guid InquiryId { get; }
    public Guid TariffId { get; }
    public string CompanyCode { get; }
    public string CompanyName { get; }
    public QuoteProductQuery Product { get; }
    public PremiumBreakdown Breakdown { get; }
    public string RuleSetCode { get; }
    public int RuleSetVersion { get; }
    public decimal CommissionPercent { get; }
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset ValidUntil { get; }
    public QuoteStatus Status { get; private set; }

    public bool IsPayableAt(DateTimeOffset now) => Status == QuoteStatus.Active && now < ValidUntil;

    /// <summary>Quote.</summary>
    public void Consume()
    {
        if (Status == QuoteStatus.Active) Status = QuoteStatus.Consumed;
    }

    public void Expire(DateTimeOffset now)
    {
        if (now < ValidUntil || Status != QuoteStatus.Active) return;
        Status = QuoteStatus.Expired;
    }

    /// <summary>
    /// Rehydrates a persisted quote snapshot.
    /// Persistence layer only.
    /// </summary>
    public static Quote Restore(
        Guid id,
        string tenantCode,
        Guid inquiryId,
        Guid tariffId,
        string companyCode,
        string companyName,
        QuoteProductQuery product,
        PremiumBreakdown breakdown,
        string ruleSetCode,
        int ruleSetVersion,
        DateTimeOffset createdAt,
        DateTimeOffset validUntil,
        decimal commissionPercent,
        QuoteStatus status)
    {
        return new Quote(
            id,
            tenantCode,
            inquiryId,
            tariffId,
            companyCode,
            companyName,
            product,
            breakdown,
            ruleSetCode,
            ruleSetVersion,
            createdAt,
            validUntil,
            commissionPercent)
        {
            Status = status,
        };
    }
}

/// <summary> (FR-QUOTE-006).</summary>
public sealed record ExcludedInsurer(string CompanyCode, string CompanyName, string ReasonCode, string Reason);

/// <summary> snapshot.</summary>
public sealed record QuoteSet(
    string TenantCode,
    Guid InquiryId,
    QuoteProductQuery Product,
    string RuleSetCode,
    int RuleSetVersion,
    decimal DiscountPercent,
    DateTimeOffset GeneratedAt,
    DateTimeOffset ExpiresAt,
    IReadOnlyList<Quote> Quotes,
    IReadOnlyList<ExcludedInsurer> Excluded)
{
    public bool IsExpiredAt(DateTimeOffset now) => now >= ExpiresAt;
}

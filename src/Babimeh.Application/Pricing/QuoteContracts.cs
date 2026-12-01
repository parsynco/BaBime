using Babimeh.Domain.Pricing;

namespace Babimeh.Application.Pricing;

/// <summary>
/// Pricing settings. Values are parameters, not code constants ().
/// </summary>
public sealed class PricingOptions
{
    public const string SectionName = "Pricing";

    /// <summary>Active tariff year () recorded in Quote snapshot.</summary>
    public int TariffYear { get; set; } = 1404;

    /// <summary>Quote validity; default 15 minutes (FR-QUOTE-003).</summary>
    public int QuoteLifetimeSeconds { get; set; } = 900;

    /// <summary>Per-company pricing timeout so one failure does not block others (FR-QUOTE-001).</summary>
    public int CompanyTimeoutSeconds { get; set; } = 5;

    public TimeSpan QuoteLifetime => TimeSpan.FromSeconds(Math.Clamp(QuoteLifetimeSeconds, 1, 3600));

    public TimeSpan CompanyTimeout => TimeSpan.FromSeconds(Math.Clamp(CompanyTimeoutSeconds, 1, 30));
}

/// <summary>Base rate for a company for requested product; null means company currently does not provide pricing.</summary>
public sealed record InsurerTariff(
    Guid TariffId,
    long PremiumBase,
    decimal MaxDiscountPercent,
    decimal CommissionPercent);

/// <summary>
/// Adapter for each insurance company. S4 implementation is mock and deterministic; real company API connection
/// is done with same contract and same Circuit Breaker/retry pattern.
/// </summary>
public interface IInsurerQuoteSource
{
    string CompanyCode { get; }

    string CompanyName { get; }

    Task<InsurerTariff?> GetTariffAsync(QuoteProductQuery query, CancellationToken cancellationToken = default);
}

public interface IQuoteStore
{
    Task SaveAsync(QuoteSet quoteSet, CancellationToken cancellationToken = default);

    /// <summary>Persists a single quote transition (for example consumption).</summary>
    Task SaveAsync(Quote quote, CancellationToken cancellationToken = default);

    Task<QuoteSet?> FindLatestAsync(string tenantCode, Guid inquiryId, CancellationToken cancellationToken = default);

    Task<Quote?> FindAsync(string tenantCode, Guid quoteId, CancellationToken cancellationToken = default);

    /// <summary>All tenant quote sets for conversion funnel report (FR-REP-003).</summary>
    Task<IReadOnlyList<QuoteSet>> ListForTenantAsync(
        string tenantCode,
        CancellationToken cancellationToken = default);
}

public sealed record GenerateQuotesCommand(
    string TenantCode,
    Guid CustomerId,
    Guid InquiryId,
    string ProductCode = InsuranceProducts.ThirdParty);

public enum QuoteFailure
{
    None = 0,
    InquiryNotFound = 1,
    InquiryNotCompleted = 2,
    ProviderUnavailable = 3,
    NotEligible = 4,
    NoOffers = 5,
}

public sealed record QuoteResult(QuoteSet? Set, QuoteFailure Failure, string? ErrorCode, string? ErrorMessage)
{
    public bool Succeeded => Set is not null && Failure == QuoteFailure.None;

    public static QuoteResult Ok(QuoteSet set) => new(set, QuoteFailure.None, null, null);

    public static QuoteResult Fail(QuoteFailure failure, string code, string message) =>
        new(null, failure, code, message);
}

public interface IQuoteService
{
    /// <summary>Parallel pricing from all active tenant companies for an approved inquiry.</summary>
    Task<QuoteResult> GenerateAsync(GenerateQuotesCommand command, CancellationToken cancellationToken = default);

    Task<QuoteSet?> GetLatestAsync(string tenantCode, Guid customerId, Guid inquiryId, CancellationToken cancellationToken = default);

    Task<Quote?> GetAsync(string tenantCode, Guid customerId, Guid quoteId, CancellationToken cancellationToken = default);
}

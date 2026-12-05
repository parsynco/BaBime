using InsuHub.Application.Auditing;
using InsuHub.Application.Inquiries;
using InsuHub.Application.Pricing;
using InsuHub.Domain.Inquiries;
using InsuHub.Domain.Pricing;
using Microsoft.Extensions.Logging;

namespace InsuHub.Infrastructure.Pricing;

/// <summary>
/// (FR-QUOTE-001) Quote breakdown.
/// Domain / RuleSet Quote
/// snapshot (FR-QUOTE-004).
/// </summary>
public sealed partial class QuoteService(
    IInquiryStore inquiries,
    IEnumerable<IInsurerQuoteSource> sources,
    IQuoteStore store,
    IInsuranceCompanyStore companies,
    ITariffStore tariffs,
    IRuleSetStore ruleSets,
    IAuditLog audit,
    PricingOptions options,
    TimeProvider timeProvider,
    ILogger<QuoteService> logger) : IQuoteService
{
    public async Task<QuoteResult> GenerateAsync(GenerateQuotesCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var inquiry = await inquiries.FindAsync(command.TenantCode, command.InquiryId, cancellationToken);
        if (inquiry is null || inquiry.CustomerId != command.CustomerId)
        {
            return QuoteResult.Fail(QuoteFailure.InquiryNotFound, "INQUIRY_NOT_FOUND", "پرونده استعلام یافت نشد.");
        }

        if (inquiry.Status != InquiryStatus.Completed || inquiry.Decision is null)
        {
            return QuoteResult.Fail(
                QuoteFailure.InquiryNotCompleted,
                "QUOTE_INQUIRY_RUNNING",
                "استعلام هنوز تکمیل نشده است؛ چند لحظه بعد دوباره تلاش کنید.");
        }

        var decision = inquiry.Decision;
        if (decision.Outcome == InquiryDecisionOutcome.PendingProvider)
        {
            return QuoteResult.Fail(
                QuoteFailure.ProviderUnavailable,
                "QUOTE_PROVIDER_UNAVAILABLE",
                "سرویس استعلام در دسترس نیست؛ پس از بازیابی دوباره تلاش کنید.");
        }

        if (decision.Outcome is InquiryDecisionOutcome.Rejected or InquiryDecisionOutcome.NeedsCorrection)
        {
            return QuoteResult.Fail(
                QuoteFailure.NotEligible,
                "QUOTE_NOT_ELIGIBLE",
                "با نتیجه فعلی استعلام امکان دریافت نرخ وجود ندارد.");
        }

        var now = timeProvider.GetUtcNow();
        var activeRuleSet = await ruleSets
            .FindActiveAsync(PricingRuleSet.Baseline.Code, cancellationToken)
            .ConfigureAwait(false);
        var ruleSet = activeRuleSet?.ToRuleSet() ?? PricingRuleSet.Baseline;
        var productCode = InsuranceProducts.Normalize(command.ProductCode);
        var catalog = await companies.ListAsync(cancellationToken).ConfigureAwait(false);
        var inactiveCompanies = catalog
            .Where(company => !company.IsActive)
            .Select(company => company.Code)
            .ToHashSet(StringComparer.Ordinal);
        var unavailableCompanies = catalog
            .Where(company => company.IsActive && !company.Offers(productCode))
            .Select(company => company.Code)
            .ToHashSet(StringComparer.Ordinal);
        var product = new QuoteProductQuery(
            command.TenantCode,
            options.TariffYear,
            VehicleGroup.Sedan,
            CoverageLimit.Standard,
            productCode);

        var discountCap = PremiumCalculator.EffectiveDiscountCap(ruleSet);
        var discountPercent = Math.Clamp(decision.NoClaimDiscountPercent, 0m, discountCap);

        var outcomes = await Task.WhenAll(
                sources.Select(source => inactiveCompanies.Contains(source.CompanyCode)
                    ? Task.FromResult<object>(Excluded(
                        source,
                        "COMPANY_INACTIVE",
                        "این شرکت در حال حاضر فعال نیست."))
                    : unavailableCompanies.Contains(source.CompanyCode)
                        ? Task.FromResult<object>(Excluded(
                            source,
                            "COMPANY_PRODUCT_UNAVAILABLE",
                            "این شرکت در حال حاضر برای محصول انتخاب‌شده نرخ ارائه نمی‌کند."))
                        : QuoteCompanyAsync(source, inquiry.Id, product, ruleSet, discountPercent, now, cancellationToken)))
            .ConfigureAwait(false);

        var quotes = outcomes.OfType<Quote>().OrderBy(q => q.Breakdown.TotalAmount).ToList();
        var excluded = outcomes.OfType<ExcludedInsurer>().ToList();

        if (quotes.Count == 0)
        {
            return QuoteResult.Fail(
                QuoteFailure.NoOffers,
                "QUOTE_NO_OFFERS",
                "در حال حاضر هیچ شرکتی برای این محصول نرخ ارائه نمی‌کند.");
        }

        var set = new QuoteSet(
            command.TenantCode,
            inquiry.Id,
            product,
            ruleSet.Code,
            ruleSet.Version,
            discountPercent,
            now,
            now + options.QuoteLifetime,
            quotes,
            excluded);

        await store.SaveAsync(set, cancellationToken);
        await audit.RecordAsync(
            new AuditEntry(
                "quotes.generated",
                $"نرخ {quotes.Count} شرکت برای استعلام {inquiry.Id} تولید شد.",
                TenantCode: command.TenantCode,
                ActorId: command.CustomerId,
                EntityType: "inquiry",
                EntityId: inquiry.Id.ToString()),
            cancellationToken);

        return QuoteResult.Ok(set);
    }

    public async Task<QuoteSet?> GetLatestAsync(
        string tenantCode,
        Guid customerId,
        Guid inquiryId,
        CancellationToken cancellationToken = default)
    {
        var inquiry = await inquiries.FindAsync(tenantCode, inquiryId, cancellationToken);
        if (inquiry is null || inquiry.CustomerId != customerId)
        {
            return null;
        }

        var set = await store.FindLatestAsync(tenantCode, inquiryId, cancellationToken);
        if (set is null)
        {
            return null;
        }

        var now = timeProvider.GetUtcNow();
        foreach (var quote in set.Quotes)
        {
            quote.Expire(now);
        }

        return set;
    }

    public async Task<Quote?> GetAsync(
        string tenantCode,
        Guid customerId,
        Guid quoteId,
        CancellationToken cancellationToken = default)
    {
        var quote = await store.FindAsync(tenantCode, quoteId, cancellationToken);
        if (quote is null)
        {
            return null;
        }

        var inquiry = await inquiries.FindAsync(tenantCode, quote.InquiryId, cancellationToken);
        if (inquiry is null || inquiry.CustomerId != customerId)
        {
            return null;
        }

        quote.Expire(timeProvider.GetUtcNow());
        return quote;
    }

    private async Task<object> QuoteCompanyAsync(
        IInsurerQuoteSource source,
        Guid inquiryId,
        QuoteProductQuery product,
        PricingRuleSet ruleSet,
        decimal discountPercent,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(options.CompanyTimeout);

        try
        {
            // (S11) adapter.
            var catalogTariff = await tariffs
                .FindActiveAsync(
                    source.CompanyCode,
                    product.ProductCode,
                    options.TariffYear,
                    DateOnly.FromDateTime(now.UtcDateTime),
                    cancellationToken)
                .ConfigureAwait(false);

            var tariff = catalogTariff is null
                ? await source.GetTariffAsync(product, timeout.Token).ConfigureAwait(false)
                : new InsurerTariff(
                    catalogTariff.Id,
                    catalogTariff.PremiumBase,
                    catalogTariff.MaxDiscountPercent,
                    catalogTariff.CommissionPercent);

            if (tariff is null)
            {
                LogNoRate(logger, source.CompanyCode);
                return Excluded(source, "COMPANY_NO_RATE", "این شرکت در حال حاضر برای این محصول نرخ ارائه نمی‌کند.");
            }

            var effectiveDiscount = Math.Min(discountPercent, PremiumCalculator.EffectiveDiscountCap(ruleSet));
            var breakdown = PremiumCalculator.Calculate(
                tariff.PremiumBase,
                ruleSet,
                effectiveDiscount,
                claimPenaltyPercent: 0m,
                extrasAmount: 0);

            return new Quote(
                Guid.NewGuid(),
                product.TenantCode,
                inquiryId,
                tariff.TariffId,
                source.CompanyCode,
                source.CompanyName,
                product,
                breakdown,
                ruleSet.Code,
                ruleSet.Version,
                now,
                now + options.QuoteLifetime,
                tariff.CommissionPercent);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            LogCompanyTimeout(logger, source.CompanyCode);
            return Excluded(source, "COMPANY_TIMEOUT", "سرویس این شرکت در زمان مجاز پاسخ نداد.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogCompanyFailure(logger, source.CompanyCode, ex);
            return Excluded(source, "COMPANY_UNAVAILABLE", "دریافت نرخ از این شرکت ممکن نشد.");
        }
    }

    private static ExcludedInsurer Excluded(IInsurerQuoteSource source, string code, string reason) =>
        new(source.CompanyCode, source.CompanyName, code, reason);

    [LoggerMessage(EventId = 4001, Level = LogLevel.Warning,
        Message = "Company {CompanyCode} returned no tariff for the requested product.")]
    private static partial void LogNoRate(ILogger logger, string companyCode);

    [LoggerMessage(EventId = 4002, Level = LogLevel.Warning,
        Message = "Quote request to company {CompanyCode} timed out.")]
    private static partial void LogCompanyTimeout(ILogger logger, string companyCode);

    [LoggerMessage(EventId = 4003, Level = LogLevel.Error,
        Message = "Quote request to company {CompanyCode} failed.")]
    private static partial void LogCompanyFailure(ILogger logger, string companyCode, Exception exception);
}

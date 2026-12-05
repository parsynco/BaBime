using System.Security.Claims;
using InsuHub.Application.Pricing;
using InsuHub.Domain.Pricing;
using InsuHub.Infrastructure.Identity;

namespace InsuHub.Web.Api;

/// <summary>
/// API S4. tenant claim.
/// </summary>
public static class QuoteEndpoints
{
    public static IEndpointRouteBuilder MapQuoteEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var group = app.MapGroup("/api/v1").RequireAuthorization("Customer");

        group.MapPost("/inquiries/{inquiryId:guid}/quotes", async (
            Guid inquiryId,
            string? product,
            ClaimsPrincipal user,
            IQuoteService quotes,
            TimeProvider timeProvider,
            CancellationToken ct) =>
        {
            if (!TryReadCaller(user, out var tenantCode, out var customerId))
            {
                return Unauthorized();
            }

            var result = await quotes.GenerateAsync(
                new GenerateQuotesCommand(tenantCode, customerId, inquiryId, InsuranceProducts.Normalize(product)),
                ct);
            if (!result.Succeeded)
            {
                return Failure(result);
            }

            return Results.Ok(new { data = Map(result.Set!, timeProvider.GetUtcNow()) });
        });

        group.MapGet("/inquiries/{inquiryId:guid}/quotes", async (
            Guid inquiryId,
            string? sort,
            string? company,
            ClaimsPrincipal user,
            IQuoteService quotes,
            TimeProvider timeProvider,
            CancellationToken ct) =>
        {
            if (!TryReadCaller(user, out var tenantCode, out var customerId))
            {
                return Unauthorized();
            }

            var normalizedSort = string.IsNullOrWhiteSpace(sort) ? "price_asc" : sort.Trim().ToLowerInvariant();
            if (normalizedSort is not ("price_asc" or "price_desc" or "company" or "discount_desc"))
            {
                return Results.Json(
                    new { error = new { code = "SORT_INVALID", message = "ترتیب مرتب‌سازی پشتیبانی نمی‌شود." } },
                    statusCode: StatusCodes.Status400BadRequest);
            }

            var set = await quotes.GetLatestAsync(tenantCode, customerId, inquiryId, ct);
            return set is null
                ? Results.Json(
                    new { error = new { code = "QUOTE_NOT_FOUND", message = "نرخی برای این استعلام ثبت نشده است." } },
                    statusCode: StatusCodes.Status404NotFound)
                : Results.Ok(new { data = Map(set, timeProvider.GetUtcNow(), normalizedSort, company) });
        });

        group.MapGet("/quotes/{quoteId:guid}", async (
            Guid quoteId,
            ClaimsPrincipal user,
            IQuoteService quotes,
            TimeProvider timeProvider,
            CancellationToken ct) =>
        {
            if (!TryReadCaller(user, out var tenantCode, out var customerId))
            {
                return Unauthorized();
            }

            var quote = await quotes.GetAsync(tenantCode, customerId, quoteId, ct);
            return quote is null
                ? Results.Json(
                    new { error = new { code = "QUOTE_NOT_FOUND", message = "نرخ یافت نشد." } },
                    statusCode: StatusCodes.Status404NotFound)
                : Results.Ok(new { data = MapQuote(quote, timeProvider.GetUtcNow()) });
        });

        return app;
    }

    public static IEndpointRouteBuilder MapGuestQuoteEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/inquiries/{inquiryId:guid}/quotes/guest", async (
            Guid inquiryId,
            string? product,
            string tenantCode,
            IQuoteService quotes,
            TimeProvider timeProvider,
            CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(tenantCode))
            {
                return Results.Json(
                    new { error = new { code = "TENANT_REQUIRED", message = "کد کارگزاری الزامی است." } },
                    statusCode: StatusCodes.Status400BadRequest);
            }

            var result = await quotes.GenerateAsync(
                new GenerateQuotesCommand(tenantCode, Guid.Empty, inquiryId, InsuranceProducts.Normalize(product)),
                ct);
            if (!result.Succeeded)
            {
                return Failure(result);
            }

            return Results.Ok(new { data = Map(result.Set!, timeProvider.GetUtcNow()) });
        }).AllowAnonymous();

        app.MapGet("/api/v1/inquiries/{inquiryId:guid}/quotes/guest", async (
            Guid inquiryId,
            string tenantCode,
            string? sort,
            string? company,
            IQuoteService quotes,
            TimeProvider timeProvider,
            CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(tenantCode))
            {
                return Results.Json(
                    new { error = new { code = "TENANT_REQUIRED", message = "کد کارگزاری الزامی است." } },
                    statusCode: StatusCodes.Status400BadRequest);
            }

            var normalizedSort = string.IsNullOrWhiteSpace(sort) ? "price_asc" : sort.Trim().ToLowerInvariant();
            if (normalizedSort is not ("price_asc" or "price_desc" or "company" or "discount_desc"))
            {
                return Results.Json(
                    new { error = new { code = "SORT_INVALID", message = "ترتیب مرتب‌سازی پشتیبانی نمی‌شود." } },
                    statusCode: StatusCodes.Status400BadRequest);
            }

            var set = await quotes.GetLatestAsync(tenantCode, Guid.Empty, inquiryId, ct);
            return set is null
                ? Results.Json(
                    new { error = new { code = "QUOTE_NOT_FOUND", message = "نرخی برای این استعلام ثبت نشده است." } },
                    statusCode: StatusCodes.Status404NotFound)
                : Results.Ok(new { data = Map(set, timeProvider.GetUtcNow(), normalizedSort, company) });
        }).AllowAnonymous();

        return app;
    }

    private static IResult Failure(QuoteResult result) => result.Failure switch
    {
        QuoteFailure.InquiryNotFound => Results.Json(
            new { error = new { code = result.ErrorCode, message = result.ErrorMessage } },
            statusCode: StatusCodes.Status404NotFound),
        QuoteFailure.InquiryNotCompleted or QuoteFailure.ProviderUnavailable => Results.Json(
            new { error = new { code = result.ErrorCode, message = result.ErrorMessage } },
            statusCode: StatusCodes.Status409Conflict),
        QuoteFailure.NotEligible => Results.Json(
            new { error = new { code = result.ErrorCode, message = result.ErrorMessage } },
            statusCode: StatusCodes.Status409Conflict),
        _ => Results.Json(
            new { error = new { code = result.ErrorCode, message = result.ErrorMessage } },
            statusCode: StatusCodes.Status503ServiceUnavailable),
    };

    private static bool TryReadCaller(ClaimsPrincipal user, out string tenantCode, out Guid customerId)
    {
        tenantCode = user.FindFirstValue(CustomerJwtIssuer.TenantCodeClaim) ?? string.Empty;
        var idValue = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub");
        customerId = Guid.Empty;
        return !string.IsNullOrWhiteSpace(tenantCode) && Guid.TryParse(idValue, out customerId);
    }

    private static object Map(
        QuoteSet set,
        DateTimeOffset now,
        string sort = "price_asc",
        string? company = null)
    {
        var quotes = set.Quotes.AsEnumerable();
        if (!string.IsNullOrWhiteSpace(company))
        {
            quotes = quotes.Where(quote =>
                string.Equals(quote.CompanyCode, company.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        quotes = sort switch
        {
            "price_desc" => quotes.OrderByDescending(quote => quote.Breakdown.TotalAmount),
            "company" => quotes.OrderBy(quote => quote.CompanyName, StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("fa-IR"), true)),
            "discount_desc" => quotes.OrderByDescending(quote => quote.Breakdown.DiscountPercent),
            _ => quotes.OrderBy(quote => quote.Breakdown.TotalAmount),
        };

        return new
        {
            inquiryId = set.InquiryId,
            ruleSet = new { code = set.RuleSetCode, version = set.RuleSetVersion },
            product = new
            {
                tariffYear = set.Product.TariffYear,
                vehicleGroup = set.Product.VehicleGroup.ToString().ToLowerInvariant(),
                coverageLimit = set.Product.CoverageLimit.ToString().ToLowerInvariant(),
            },
            discountPercent = set.DiscountPercent,
            generatedAt = set.GeneratedAt,
            expiresAt = set.ExpiresAt,
            expired = set.IsExpiredAt(now),
            quotes = quotes.Select(q => MapQuote(q, now)).ToArray(),
            excluded = set.Excluded.Select(e => new
            {
                companyCode = e.CompanyCode,
                companyName = e.CompanyName,
                reasonCode = e.ReasonCode,
                reason = e.Reason,
            }),
        };
    }

    private static object MapQuote(Quote quote, DateTimeOffset now) => new
    {
        id = quote.Id,
        companyCode = quote.CompanyCode,
        companyName = quote.CompanyName,
        tariffId = quote.TariffId,
        ruleSetCode = quote.RuleSetCode,
        ruleSetVersion = quote.RuleSetVersion,
        discountPercent = quote.Breakdown.DiscountPercent,
        breakdown = new
        {
            premiumBase = quote.Breakdown.PremiumBase,
            discountAmount = quote.Breakdown.DiscountAmount,
            penaltyAmount = quote.Breakdown.PenaltyAmount,
            extrasAmount = quote.Breakdown.ExtrasAmount,
            leviesAmount = quote.Breakdown.LeviesAmount,
            roundingAdjustment = quote.Breakdown.RoundingAdjustment,
            totalAmount = quote.Breakdown.TotalAmount,
        },
        totalAmount = quote.Breakdown.TotalAmount,
        status = quote.Status.ToString().ToLowerInvariant(),
        validUntil = quote.ValidUntil,
        payable = quote.IsPayableAt(now),
    };

    private static IResult Unauthorized() => Results.Json(
        new { error = new { code = "AUTH_UNAUTHORIZED", message = "احراز هویت نشده است." } },
        statusCode: StatusCodes.Status401Unauthorized);
}

namespace Babimeh.Domain.Pricing;

public enum VehicleGroup
{
    Sedan = 0,
    Suv = 1,
    Pickup = 2,
}

public enum CoverageLimit
{
    Standard = 0,
    Higher = 1,
}

/// <summary>
///.
/// MVP (/) Quote snapshot.
/// </summary>
public sealed record QuoteProductQuery(
    string TenantCode,
    int TariffYear,
    VehicleGroup VehicleGroup,
    CoverageLimit CoverageLimit,
    string ProductCode = InsuranceProducts.ThirdParty)
{
    public static QuoteProductQuery ForYear(string tenantCode, int tariffYear) =>
        new(tenantCode, tariffYear, VehicleGroup.Sedan, CoverageLimit.Standard);

    public static QuoteProductQuery ForProduct(string tenantCode, int tariffYear, string productCode) =>
        new(tenantCode, tariffYear, VehicleGroup.Sedan, CoverageLimit.Standard, InsuranceProducts.Normalize(productCode));
}

/// <summary>FR-QUOTE-005: supported quote products.</summary>
public static class InsuranceProducts
{
    public const string ThirdParty = "third_party";

    public const string Body = "body";

    public static string Normalize(string? productCode)
    {
        var normalized = (productCode ?? string.Empty).Trim().ToLowerInvariant();
        return normalized == Body ? Body : ThirdParty;
    }
}

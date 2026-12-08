using InsuHub.Domain.Pricing;

namespace InsuHub.Infrastructure.Pricing;

/// <summary>
/// Complete seed data for Iranian insurance companies licensed by Central Insurance of Iran.
/// Used by <see cref="Persistence.PricingCatalogSeeder"/> and in-memory stores.
/// </summary>
public static class InsuranceCompanySeedData
{
    public sealed record CompanySeed(
        string Code,
        string Name,
        int? FoundedYear,
        int? BranchCount,
        string InsuranceTypes = "third_party,body",
        string Products = "third_party,body",
        int? UserStars = null,
        string LogoExtension = ".png");

    public static IReadOnlyList<CompanySeed> All { get; } =
    [
        new("iran", "بیمه ایران", 1314, 54, UserStars: 4),
        new("asia", "بیمه آسیا", 1337, 111, UserStars: 4),
        new("alborz", "بیمه البرز", 1338, 61, UserStars: 4, LogoExtension: ".svg"),
        new("dana", "بیمه دانا", 1352, 86, UserStars: 4, LogoExtension: ".svg"),
        new("moallem", "بیمه معلم", 1382, 63, UserStars: 4),
        new("karafarin", "بیمه کارآفرین", 1381, 56, UserStars: 4, LogoExtension: ".svg"),
        new("parsian", "بیمه پارسیان", 1382, 73, UserStars: 4),
        new("hekmat-saba", "بیمه حکمت صبا", 1390, null, UserStars: 3, LogoExtension: ".svg"),
        new("sina", "بیمه سینا", 1383, 63, UserStars: 4),
        new("saman", "بیمه سامان", 1383, 35, UserStars: 4),
        new("razi", "بیمه رازی", 1382, 45, UserStars: 4, LogoExtension: ".svg"),
        new("novin", "بیمه نوین", 1384, 65, UserStars: 3),
        new("day", "بیمه دی", 1383, 53, UserStars: 4),
        new("mellat", "بیمه ملت", 1383, 27, UserStars: 5, LogoExtension: ".svg"),
        new("hafez", "بیمه حافظ", 1386, null, UserStars: 3, LogoExtension: ".svg"),
        new("iran-moein", "بیمه ایران معین", 1390, null, UserStars: 3, LogoExtension: ".svg"),
        new("arman", "بیمه آرمان", 1387, 37, UserStars: 4, LogoExtension: ".svg"),
        new("pasargad", "بیمه پاسارگاد", 1385, 88, UserStars: 4),
        new("sarmad", "بیمه سرمد", 1391, 37, UserStars: 4, LogoExtension: ".svg"),
        new("kowsar", "بیمه کوثر", 1389, 41, UserStars: 4, LogoExtension: ".svg"),
        new("asmari", "بیمه آسماری", 1392, null, UserStars: 3, LogoExtension: ".svg"),
        new("taavon", "بیمه تعاون", 1392, 38, UserStars: 4, LogoExtension: ".svg"),
        new("ma", "بیمه ما", 1390, 46, UserStars: 4, LogoExtension: ".svg"),
        new("mihan", "بیمه میهن", 1386, 43, UserStars: 3, LogoExtension: ".svg"),
        new("tosee", "بیمه توسعة", 1383, null, UserStars: 3, LogoExtension: ".svg"),
        new("pardis", "بیمه پردیس", 1394, null, UserStars: 3, LogoExtension: ".svg"),
        new("hooshmand-farda", "بیمه هوشمند فردا", 1397, null, UserStars: 3, LogoExtension: ".svg"),
        new("tejarat-no", "بیمه تجارت نو", 1383, 37, UserStars: 3, LogoExtension: ".svg"),
    ];

    public static InsuranceCompany ToCompany(CompanySeed seed, DateTimeOffset now, string? logoPath = null)
    {
        var ext = seed.LogoExtension;
        var path = logoPath ?? $"/images/companies/{seed.Code}{ext}";
        return InsuranceCompany.Create(
            seed.Code,
            seed.Name,
            seed.Products,
            logoUrl: path,
            isActive: true,
            createdAt: now,
            imageLogoUrl: path,
            foundedYear: seed.FoundedYear,
            branchCount: seed.BranchCount,
            userStars: seed.UserStars,
            insuranceTypes: seed.InsuranceTypes);
    }
}
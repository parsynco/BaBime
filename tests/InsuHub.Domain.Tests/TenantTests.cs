using InsuHub.Domain.Tenancy;

namespace InsuHub.Domain.Tests;

public sealed class TenantTests
{
    private static Tenant CreateTenant(TenantStatus status) => new()
    {
        Code = "demo-broker",
        Status = status,
        Branding = new TenantBranding
        {
            DisplayName = "کارگزاری نمونه",
            PrimaryColor = "#0F6F5C",
            SecondaryColor = "#F2B544",
        },
    };

    [Theory]
    [InlineData(TenantStatus.Active, true)]
    [InlineData(TenantStatus.Trial, true)]
    [InlineData(TenantStatus.Suspended, false)]
    public void IsActiveReflectsStatus(TenantStatus status, bool expected)
    {
        Assert.Equal(expected, CreateTenant(status).IsActive);
    }

    [Theory]
    [InlineData(" Demo-Broker ", "demo-broker")]
    [InlineData("ALBORZ", "alborz")]
    [InlineData(null, "")]
    public void NormalizeCodeTrimsAndLowercases(string? input, string expected)
    {
        Assert.Equal(expected, Tenant.NormalizeCode(input));
    }

    [Theory]
    [InlineData("#0f6f5c", "#0F6F5C")]
    [InlineData(" #0F6F5C ", null)]
    [InlineData("0F6F5C", null)]
    [InlineData("#FFF", null)]
    [InlineData("#GG0000", null)]
    public void BrandingColorNormalizesOnlySixDigitHex(string input, string? expected)
    {
        var valid = BrandingColor.TryNormalizeHex(input, out var normalized);

        Assert.Equal(expected is not null, valid);
        if (expected is not null)
        {
            Assert.Equal(expected, normalized);
        }
    }

    [Fact]
    public void BrandingColorContrastUsesWcagLuminance()
    {
        Assert.Equal(21d, BrandingColor.ContrastRatio("#000000", "#FFFFFF"), 2);
        Assert.True(BrandingColor.ContrastRatio("#0F6F5C", "#FFFFFF") >= BrandingColor.MinimumPrimaryContrast);
        Assert.True(BrandingColor.ContrastRatio("#F2B544", "#FFFFFF") < BrandingColor.MinimumPrimaryContrast);
    }
}

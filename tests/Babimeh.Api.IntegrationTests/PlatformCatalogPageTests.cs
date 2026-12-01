using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Babimeh.Api.IntegrationTests;

/// <summary>FR-ADM-003/004/005: tenant.</summary>
public sealed class PlatformCatalogPageTests
{
    private const string PlatformEmail = "admin@babimeh.local";
    private const string PlatformPassword = "Admin!23456";
    private const string TenantEmail = "tenant@demo.local";
    private const string TenantPassword = "Tenant!23456";

    [Fact]
    public async Task TenantAdminCannotOpenPlatformCatalogPages()
    {
        using var factory = new BabimehWebApplicationFactory();
        using var client = CreateClient(factory);
        await LoginAsync(client, factory.StaffOtp, TenantEmail, TenantPassword);

        foreach (var path in new[] { "/admin/companies", "/admin/tariffs", "/admin/rulesets" })
        {
            var response = await client.GetAsync(path);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }
    }

    [Fact]
    public async Task PlatformAdminManagesCompanyTariffRuleSetAndDryRun()
    {
        using var factory = new BabimehWebApplicationFactory();
        using var client = CreateClient(factory);
        await LoginAsync(client, factory.StaffOtp, PlatformEmail, PlatformPassword);

        var page = await client.GetAsync("/admin/companies");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        var html = await page.Content.ReadAsStringAsync();
        Assert.Contains("بیمه آسیا", html, StringComparison.Ordinal);

        var created = await client.PostAsync(
            "/admin/companies?handler=Create",
            Form(new Dictionary<string, string>
            {
                ["Input.Code"] = "test-co",
                ["Input.Name"] = "بیمه آزمون",
                ["Input.LogoUrl"] = "https://example.test/logo.png",
                ["Input.IsActive"] = "true",
                ["__RequestVerificationToken"] = ExtractAntiforgeryToken(html),
            }));
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        Assert.Contains("به کاتالوگ اضافه شد", await created.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        var afterCreate = await (await client.GetAsync("/admin/companies")).Content.ReadAsStringAsync();
        Assert.Contains("data-company-code=\"test-co\"", afterCreate, StringComparison.Ordinal);

        var toggled = await client.PostAsync(
            "/admin/companies?handler=Toggle",
            Form(new Dictionary<string, string>
            {
                ["code"] = "test-co",
                ["active"] = "false",
                ["__RequestVerificationToken"] = ExtractAntiforgeryToken(afterCreate),
            }));
        Assert.Equal(HttpStatusCode.OK, toggled.StatusCode);
        Assert.Contains("غیرفعال شد", await toggled.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        var tariffs = await client.GetAsync("/admin/tariffs");
        var tariffsHtml = await tariffs.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, tariffs.StatusCode);

        var createdTariff = await client.PostAsync(
            "/admin/tariffs?handler=Create",
            Form(new Dictionary<string, string>
            {
                ["Input.CompanyCode"] = "asia",
                ["Input.Year"] = "1404",
                ["Input.PremiumBase"] = "45000000",
                ["Input.MaxDiscountPercent"] = "50",
                ["Input.CommissionPercent"] = "10",
                ["Input.EffectiveFrom"] = "2026-01-01",
                ["__RequestVerificationToken"] = ExtractAntiforgeryToken(tariffsHtml),
            }));
        Assert.Equal(HttpStatusCode.OK, createdTariff.StatusCode);
        Assert.Contains("نسخه جدید تعرفه فعال شد", await createdTariff.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        var rules = await client.GetAsync("/admin/rulesets");
        var rulesHtml = await rules.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, rules.StatusCode);

        var createdRuleSet = await client.PostAsync(
            "/admin/rulesets?handler=Create",
            Form(new Dictionary<string, string>
            {
                ["Input.Code"] = "baseline-1404",
                ["Input.RoundingUnit"] = "1000",
                ["Input.MaxDiscountPercent"] = "60",
                ["Input.DefaultLeviesAmount"] = "100000",
                ["__RequestVerificationToken"] = ExtractAntiforgeryToken(rulesHtml),
            }));
        Assert.Equal(HttpStatusCode.OK, createdRuleSet.StatusCode);
        var ruleSetBody = await createdRuleSet.Content.ReadAsStringAsync();
        Assert.Contains("نسخه جدید RuleSet فعال شد", ruleSetBody, StringComparison.Ordinal);

        var dryRun = await client.PostAsync(
            "/admin/rulesets?handler=DryRun",
            Form(new Dictionary<string, string>
            {
                ["DryRun.RuleSet"] = "baseline-1404:2",
                ["DryRun.PremiumBase"] = "40000000",
                ["DryRun.DiscountPercent"] = "90",
                ["DryRun.ClaimPenaltyPercent"] = "10",
                ["DryRun.ExtrasAmount"] = "500000",
                ["DryRun.LeviesAmount"] = string.Empty,
                ["__RequestVerificationToken"] = ExtractAntiforgeryToken(ruleSetBody),
            }));
        Assert.Equal(HttpStatusCode.OK, dryRun.StatusCode);
        var dryRunBody = await dryRun.Content.ReadAsStringAsync();
        Assert.Contains("مبلغ قابل پرداخت", dryRunBody, StringComparison.Ordinal);
        Assert.Contains("v2", dryRunBody, StringComparison.Ordinal);
    }

    private static HttpClient CreateClient(BabimehWebApplicationFactory factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = true,
            HandleCookies = true,
        });

    private static FormUrlEncodedContent Form(Dictionary<string, string> values) => new(values);

    private static async Task LoginAsync(
        HttpClient client,
        CapturingStaffDeviceOtpService otp,
        string email,
        string password)
    {
        var loginPage = await client.GetAsync("/admin/login");
        var html = await loginPage.Content.ReadAsStringAsync();

        var response = await client.PostAsync(
            "/admin/login",
            Form(new Dictionary<string, string>
            {
                ["Input.Email"] = email,
                ["Input.Password"] = password,
                ["Input.RememberMe"] = "false",
                ["__RequestVerificationToken"] = ExtractAntiforgeryToken(html),
            }));

        var body = await response.Content.ReadAsStringAsync();
        if (response.RequestMessage?.RequestUri?.AbsolutePath.Contains("/admin/login/otp", StringComparison.OrdinalIgnoreCase) == true
            || body.Contains("تأیید دستگاه جدید", StringComparison.Ordinal))
        {
            response = await client.PostAsync(
                "/admin/login/otp",
                Form(new Dictionary<string, string>
                {
                    ["Input.Code"] = otp.LastCode ?? string.Empty,
                    ["__RequestVerificationToken"] = ExtractAntiforgeryToken(body),
                }));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        Assert.DoesNotContain(
            "ایمیل یا رمز عبور نادرست",
            await response.Content.ReadAsStringAsync(),
            StringComparison.Ordinal);
    }

    private static string ExtractAntiforgeryToken(string html)
    {
        var match = Regex.Match(
            html,
            "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"",
            RegexOptions.CultureInvariant);

        Assert.True(match.Success, "Antiforgery token was not rendered.");
        return match.Groups[1].Value;
    }
}

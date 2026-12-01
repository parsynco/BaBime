using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Babimeh.Api.IntegrationTests;

/// <summary>
/// / (FR-REP-005/006 FR-BIZ):
/// Platform admin tenant
///.
/// </summary>
public sealed class ReportAccessSecurityTests
{
    private const string PlatformEmail = "admin@babimeh.local";
    private const string PlatformPassword = "Admin!23456";
    private const string TenantEmail = "tenant@demo.local";
    private const string TenantPassword = "Tenant!23456";

    [Fact]
    public async Task AnonymousUsersAreRedirectedToLogin()
    {
        using var factory = new BabimehWebApplicationFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
        });

        foreach (var path in new[]
                 {
                     "/admin/reports",
                     "/admin/reports?handler=ExportUsageCsv",
                     "/admin/reports?handler=ExportPlatformCsv",
                 })
        {
            var response = await client.GetAsync(path);
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            Assert.Contains("/admin/login", response.Headers.Location?.OriginalString, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task TenantAdminCannotSwitchTenantOrReadPlatformReport()
    {
        using var factory = new BabimehWebApplicationFactory();
        using var client = CreateClient(factory);
        await LoginAsync(client, factory.StaffOtp, TenantEmail, TenantPassword);

        var page = await client.GetAsync("/admin/reports?tenant=alborz");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        var html = await page.Content.ReadAsStringAsync();
        Assert.DoesNotContain("data-platform-report", html, StringComparison.Ordinal);
        Assert.DoesNotContain("کارگزاری البرز", html, StringComparison.Ordinal);

        var platformExport = await client.GetAsync(
            "/admin/reports?handler=ExportPlatformCsv&from=2026-01-01&until=2026-12-31");
        Assert.Equal(HttpStatusCode.Forbidden, platformExport.StatusCode);

        // tenant.
        var usageExport = await client.GetAsync(
            "/admin/reports?handler=ExportUsageCsv&tenant=alborz&from=2026-01-01&until=2026-12-31");
        Assert.Equal(HttpStatusCode.OK, usageExport.StatusCode);
        Assert.Contains(
            "usage-demo-broker-",
            usageExport.Content.Headers.ContentDisposition?.FileNameStar
                ?? usageExport.Content.Headers.ContentDisposition?.FileName
                ?? string.Empty,
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task TenantAdminCannotOpenPlatformBillingOrPlans()
    {
        using var factory = new BabimehWebApplicationFactory();
        using var client = CreateClient(factory);
        await LoginAsync(client, factory.StaffOtp, TenantEmail, TenantPassword);

        foreach (var path in new[]
                 {
                     "/admin/tenants/demo-broker/billing",
                     "/admin/plans",
                     "/admin/tenants",
                 })
        {
            var response = await client.GetAsync(path);
            Assert.True(
                response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound,
                $"{path} returned {(int)response.StatusCode}.");
        }
    }

    [Fact]
    public async Task PlatformAdminCanOpenTenantBilling()
    {
        using var factory = new BabimehWebApplicationFactory();
        using var client = CreateClient(factory);
        await LoginAsync(client, factory.StaffOtp, PlatformEmail, PlatformPassword);

        var billing = await client.GetAsync("/admin/tenants/demo-broker/billing");
        Assert.Equal(HttpStatusCode.OK, billing.StatusCode);
        Assert.Contains("صورتحساب اشتراک", await billing.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    private static HttpClient CreateClient(BabimehWebApplicationFactory factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = true,
            HandleCookies = true,
        });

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
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Input.Email"] = email,
                ["Input.Password"] = password,
                ["Input.RememberMe"] = "false",
                ["__RequestVerificationToken"] = ExtractAntiforgeryToken(html),
            }));

        var body = await response.Content.ReadAsStringAsync();
        if (body.Contains("تأیید دستگاه جدید", StringComparison.Ordinal))
        {
            response = await client.PostAsync(
                "/admin/login/otp",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["Input.Code"] = otp.LastCode ?? string.Empty,
                    ["__RequestVerificationToken"] = ExtractAntiforgeryToken(body),
                }));
        }

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain("ایمیل یا رمز عبور نادرست", body, StringComparison.Ordinal);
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

using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Babimeh.Api.IntegrationTests;

/// <summary>
/// FR-REP-001/004/007: tenant
/// CSV `report.export` audit.
/// </summary>
public sealed class AdminReportsPageTests
{
    private const string PlatformEmail = "admin@babimeh.local";
    private const string PlatformPassword = "Admin!23456";
    private const string TenantEmail = "tenant@demo.local";
    private const string TenantPassword = "Tenant!23456";

    [Fact]
    public async Task TenantAdminSeesOwnTenantOnly()
    {
        using var factory = new BabimehWebApplicationFactory();
        using var client = CreateClient(factory);
        await LoginAsync(client, factory.StaffOtp, TenantEmail, TenantPassword);

        var page = await client.GetAsync("/admin/reports");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        var html = await page.Content.ReadAsStringAsync();
        Assert.Contains("گزارش‌های عملیاتی", html, StringComparison.Ordinal);
        Assert.Contains("data-report-total", html, StringComparison.Ordinal);
        Assert.Contains("سلامت سرویس‌های استعلام", html, StringComparison.Ordinal);
        Assert.Contains("قیف تبدیل", html, StringComparison.Ordinal);
        Assert.Contains("عملکرد کارشناسان", html, StringComparison.Ordinal);
        Assert.Contains("مصرف پلن و صورتحساب", html, StringComparison.Ordinal);
        Assert.Contains("data-report-usage", html, StringComparison.Ordinal);
        Assert.DoesNotContain("data-platform-report", html, StringComparison.Ordinal);
        Assert.DoesNotContain("name=\"tenant\"", html, StringComparison.Ordinal);

        // tenant tenant.
        var forced = await client.GetAsync("/admin/reports?tenant=alborz");
        Assert.Equal(HttpStatusCode.OK, forced.StatusCode);
        var forcedHtml = await forced.Content.ReadAsStringAsync();
        Assert.DoesNotContain("کارگزاری البرز", forcedHtml, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PlatformAdminCanSwitchTenant()
    {
        using var factory = new BabimehWebApplicationFactory();
        using var client = CreateClient(factory);
        await LoginAsync(client, factory.StaffOtp, PlatformEmail, PlatformPassword);

        var page = await client.GetAsync("/admin/reports?tenant=alborz");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        var html = await page.Content.ReadAsStringAsync();
        Assert.Contains("name=\"tenant\"", html, StringComparison.Ordinal);
        Assert.Contains("کارگزاری البرز", html, StringComparison.Ordinal);
        Assert.Contains("data-report-total", html, StringComparison.Ordinal);
        Assert.Contains("گزارش سراسری کارگزاری‌ها", html, StringComparison.Ordinal);
        Assert.Contains("data-platform-report", html, StringComparison.Ordinal);
        Assert.Contains("data-platform-row=\"alborz\"", html, StringComparison.Ordinal);
        Assert.Contains("data-usage-empty", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CsvExportHasBomAndIsAudited()
    {
        using var factory = new BabimehWebApplicationFactory();
        using var client = CreateClient(factory);
        await LoginAsync(client, factory.StaffOtp, TenantEmail, TenantPassword);

        var response = await client.GetAsync("/admin/reports?handler=ExportCsv&from=2026-01-01&until=2026-12-31");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/csv", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains(
            "cases-demo-broker-20260101-20261231.csv",
            response.Content.Headers.ContentDisposition?.FileNameStar
                ?? response.Content.Headers.ContentDisposition?.FileName
                ?? string.Empty,
            StringComparison.Ordinal);

        var bytes = await response.Content.ReadAsByteArrayAsync();
        Assert.Equal([0xEF, 0xBB, 0xBF], bytes[..3]);

        var csv = System.Text.Encoding.UTF8.GetString(bytes[3..]);
        Assert.Contains("شماره سفارش,شرکت بیمه,وضعیت", csv, StringComparison.Ordinal);

        var audit = await client.GetAsync("/admin/audit?Action=report.export");
        Assert.Equal(HttpStatusCode.OK, audit.StatusCode);
        Assert.Contains("report.export", await audit.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task UsageAndPlatformCsvExportsRespectRoles()
    {
        using var factory = new BabimehWebApplicationFactory();

        using var tenantClient = CreateClient(factory);
        await LoginAsync(tenantClient, factory.StaffOtp, TenantEmail, TenantPassword);

        var usage = await tenantClient.GetAsync(
            "/admin/reports?handler=ExportUsageCsv&from=2026-01-01&until=2026-12-31");
        Assert.Equal(HttpStatusCode.OK, usage.StatusCode);
        Assert.Equal("text/csv", usage.Content.Headers.ContentType?.MediaType);
        Assert.Contains(
            "usage-demo-broker-20260101-20261231.csv",
            usage.Content.Headers.ContentDisposition?.FileNameStar
                ?? usage.Content.Headers.ContentDisposition?.FileName
                ?? string.Empty,
            StringComparison.Ordinal);
        var usageBytes = await usage.Content.ReadAsByteArrayAsync();
        Assert.Equal([0xEF, 0xBB, 0xBF], usageBytes[..3]);
        Assert.Contains(
            "شماره فاکتور,پلن,دوره",
            System.Text.Encoding.UTF8.GetString(usageBytes[3..]),
            StringComparison.Ordinal);

        // tenant.
        var forbidden = await tenantClient.GetAsync(
            "/admin/reports?handler=ExportPlatformCsv&from=2026-01-01&until=2026-12-31");
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

        using var platformClient = CreateClient(factory);
        await LoginAsync(platformClient, factory.StaffOtp, PlatformEmail, PlatformPassword);

        var platform = await platformClient.GetAsync(
            "/admin/reports?handler=ExportPlatformCsv&from=2026-01-01&until=2026-12-31");
        Assert.Equal(HttpStatusCode.OK, platform.StatusCode);
        Assert.Contains(
            "platform-20260101-20261231.csv",
            platform.Content.Headers.ContentDisposition?.FileNameStar
                ?? platform.Content.Headers.ContentDisposition?.FileName
                ?? string.Empty,
            StringComparison.Ordinal);
        var platformCsv = System.Text.Encoding.UTF8.GetString(
            (await platform.Content.ReadAsByteArrayAsync())[3..]);
        Assert.Contains("کارگزاری,کد,پلن", platformCsv, StringComparison.Ordinal);
        Assert.Contains("demo-broker", platformCsv, StringComparison.Ordinal);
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

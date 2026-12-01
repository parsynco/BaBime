using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Babimeh.Api.IntegrationTests;

/// <summary>
/// FR-BIZ-002/005/007/025:
/// Platform admin User invitation.
/// </summary>
public sealed class TenantBillingInvoicePageTests
{
    private const string PlatformEmail = "admin@babimeh.local";
    private const string PlatformPassword = "Admin!23456";
    private const string TenantEmail = "tenant@demo.local";
    private const string TenantPassword = "Tenant!23456";

    [Fact]
    public async Task TenantAdminCannotOpenBillingPage()
    {
        using var factory = new BabimehWebApplicationFactory();
        using var client = CreateClient(factory);
        await LoginAsync(client, factory.StaffOtp, TenantEmail, TenantPassword);

        var response = await client.GetAsync("/admin/tenants/demo-broker/billing");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task PlatformAdminIssuesItemizedInvoiceOncePerPeriod()
    {
        using var factory = new BabimehWebApplicationFactory();
        using var client = CreateClient(factory);
        await LoginAsync(client, factory.StaffOtp, PlatformEmail, PlatformPassword);

        await CreatePlanAsync(client, "invoice-plan", "صورتحساب", monthlyPrice: 100_000_000, annualPrice: 1_020_000_000, maxUsers: 30);
        await AssignAsync(client, "alborz", "invoice-plan", "monthly");

        var page = await client.GetAsync("/admin/tenants/alborz/billing");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        var html = await page.Content.ReadAsStringAsync();
        Assert.Contains("صورتحساب اشتراک", html, StringComparison.Ordinal);
        Assert.Contains("دوره ماهانه", html, StringComparison.Ordinal);

        var defaultStart = Regex.Match(
            html,
            "name=\"periodStart\"[^>]*value=\"([0-9]{4}-[0-9]{2}-[0-9]{2})\"",
            RegexOptions.CultureInvariant);
        Assert.True(defaultStart.Success, "Default period start was not rendered.");

        var issued = await client.PostAsync(
            "/admin/tenants/alborz/billing?handler=Issue",
            Form(new Dictionary<string, string>
            {
                ["code"] = "alborz",
                ["periodStart"] = defaultStart.Groups[1].Value,
                ["__RequestVerificationToken"] = ExtractAntiforgeryToken(html),
            }));

        Assert.Equal(HttpStatusCode.OK, issued.StatusCode);
        var issuedHtml = await issued.Content.ReadAsStringAsync();
        Assert.Contains("صادر شد", issuedHtml, StringComparison.Ordinal);
        Assert.Contains("data-invoice-total=\"110000000\"", issuedHtml, StringComparison.Ordinal);
        Assert.Contains("مالیات بر ارزش افزوده (10٪)", issuedHtml, StringComparison.Ordinal);
        Assert.Contains("اشتراک پلن «صورتحساب» (ماهانه)", issuedHtml, StringComparison.Ordinal);
        Assert.Contains("مبلغ نهایی", issuedHtml, StringComparison.Ordinal);

        //.
        var duplicate = await client.PostAsync(
            "/admin/tenants/alborz/billing?handler=Issue",
            Form(new Dictionary<string, string>
            {
                ["code"] = "alborz",
                ["periodStart"] = defaultStart.Groups[1].Value,
                ["__RequestVerificationToken"] = ExtractAntiforgeryToken(issuedHtml),
            }));

        Assert.Equal(HttpStatusCode.OK, duplicate.StatusCode);
        Assert.Contains(
            "قبلاً صورتحساب صادر شده است",
            await duplicate.Content.ReadAsStringAsync(),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task InviteIsRejectedWhenPlanSeatsAreFull()
    {
        using var factory = new BabimehWebApplicationFactory();
        using var platform = CreateClient(factory);
        await LoginAsync(platform, factory.StaffOtp, PlatformEmail, PlatformPassword);

        await CreatePlanAsync(platform, "single-seat", "یک‌نفره", monthlyPrice: 5_000_000, annualPrice: 0, maxUsers: 1);
        await AssignAsync(platform, "demo-broker", "single-seat", "monthly");

        using var tenantClient = CreateClient(factory);
        await LoginAsync(tenantClient, factory.StaffOtp, TenantEmail, TenantPassword);

        var usersPage = await tenantClient.GetAsync("/admin/users");
        Assert.Equal(HttpStatusCode.OK, usersPage.StatusCode);
        var html = await usersPage.Content.ReadAsStringAsync();

        var response = await tenantClient.PostAsync(
            "/admin/users?handler=Invite",
            Form(new Dictionary<string, string>
            {
                ["Input.Email"] = "extra@demo.local",
                ["Input.DisplayName"] = "کاربر اضافه",
                ["Input.Role"] = "issuance_expert",
                ["__RequestVerificationToken"] = ExtractAntiforgeryToken(html),
            }));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("سقف کاربران پلن", body, StringComparison.Ordinal);
        Assert.DoesNotContain("دعوت برای", body, StringComparison.Ordinal);
        Assert.DoesNotContain("/admin/invite?token=", body, StringComparison.Ordinal);
    }

    private static async Task CreatePlanAsync(
        HttpClient client,
        string code,
        string name,
        long monthlyPrice,
        long annualPrice,
        int maxUsers)
    {
        var plansPage = await client.GetAsync("/admin/plans");
        var html = await plansPage.Content.ReadAsStringAsync();

        var response = await client.PostAsync(
            "/admin/plans?handler=Create",
            Form(new Dictionary<string, string>
            {
                ["Input.Code"] = code,
                ["Input.Name"] = name,
                ["Input.MonthlyPrice"] = monthlyPrice.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["Input.AnnualPrice"] = annualPrice.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["Input.MaxUsers"] = maxUsers.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["Input.MaxCasesPerMonth"] = string.Empty,
                ["Input.OcrQuota"] = string.Empty,
                ["Input.SmsQuota"] = string.Empty,
                ["Input.Modules"] = string.Empty,
                ["__RequestVerificationToken"] = ExtractAntiforgeryToken(html),
            }));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("پلن جدید ثبت شد", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    private static async Task AssignAsync(
        HttpClient client,
        string tenantCode,
        string planCode,
        string billingPeriod)
    {
        var plansPage = await client.GetAsync("/admin/plans");
        var html = await plansPage.Content.ReadAsStringAsync();

        var response = await client.PostAsync(
            "/admin/plans?handler=Assign",
            Form(new Dictionary<string, string>
            {
                ["tenantCode"] = tenantCode,
                ["planCode"] = planCode,
                ["billingPeriod"] = billingPeriod,
                ["__RequestVerificationToken"] = ExtractAntiforgeryToken(html),
            }));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("اشتراک tenant ثبت شد", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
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

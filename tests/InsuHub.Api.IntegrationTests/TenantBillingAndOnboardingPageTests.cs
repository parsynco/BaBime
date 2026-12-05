using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;

namespace InsuHub.Api.IntegrationTests;

/// <summary>
/// FR-ADM-001 (wizard) FR-ADM-006 () FR-BIZ-001 (Tenant subscription):
/// Plan usage.
/// </summary>
public sealed class TenantBillingAndOnboardingPageTests
{
    private const string PlatformEmail = "admin@insuhub.local";
    private const string PlatformPassword = "Admin!23456";
    private const string TenantEmail = "tenant@demo.local";
    private const string TenantPassword = "Tenant!23456";

    [Fact]
    public async Task TenantAdminCannotOpenPlatformPlansOrWizard()
    {
        using var factory = new InsuHubWebApplicationFactory();
        using var client = CreateClient(factory);
        await LoginAsync(client, factory.StaffOtp, TenantEmail, TenantPassword);

        foreach (var path in new[] { "/admin/plans", "/admin/tenants/demo-broker/onboarding" })
        {
            var response = await client.GetAsync(path);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }
    }

    [Fact]
    public async Task PlatformAdminManagesPlansAndAssignsSubscription()
    {
        using var factory = new InsuHubWebApplicationFactory();
        using var client = CreateClient(factory);
        await LoginAsync(client, factory.StaffOtp, PlatformEmail, PlatformPassword);

        var plansPage = await client.GetAsync("/admin/plans");
        Assert.Equal(HttpStatusCode.OK, plansPage.StatusCode);
        var plansHtml = await plansPage.Content.ReadAsStringAsync();
        Assert.Contains("data-plan-code=\"basic\"", plansHtml, StringComparison.Ordinal);

        var created = await client.PostAsync(
            "/admin/plans?handler=Create",
            Form(new Dictionary<string, string>
            {
                ["Input.Code"] = "growth",
                ["Input.Name"] = "رشد",
                ["Input.MonthlyPrice"] = "150000000",
                ["Input.AnnualPrice"] = "1530000000",
                ["Input.MaxUsers"] = "30",
                ["Input.MaxCasesPerMonth"] = "20000",
                ["Input.OcrQuota"] = string.Empty,
                ["Input.SmsQuota"] = string.Empty,
                ["Input.Modules"] = "third_party,body",
                ["__RequestVerificationToken"] = ExtractAntiforgeryToken(plansHtml),
            }));
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var createdHtml = await created.Content.ReadAsStringAsync();
        Assert.Contains("پلن جدید ثبت شد", createdHtml, StringComparison.Ordinal);
        Assert.Contains("data-plan-code=\"growth\"", createdHtml, StringComparison.Ordinal);

        var updated = await client.PostAsync(
            "/admin/plans?handler=Update",
            Form(new Dictionary<string, string>
            {
                ["code"] = "growth",
                ["name"] = "رشد",
                ["monthlyPrice"] = "180000000",
                ["annualPrice"] = "1836000000",
                ["maxUsers"] = "25",
                ["maxCasesPerMonth"] = "15000",
                ["ocrQuota"] = "3000",
                ["smsQuota"] = string.Empty,
                ["modules"] = "third_party",
                ["quarterlyDiscountPercent"] = "10",
                ["yearlyDiscountPercent"] = "20",
                ["__RequestVerificationToken"] = ExtractAntiforgeryToken(createdHtml),
            }));
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        var updatedHtml = await updated.Content.ReadAsStringAsync();
        Assert.Contains("180,000,000", updatedHtml, StringComparison.Ordinal);
        Assert.Contains("10٪ فصلی", updatedHtml, StringComparison.Ordinal);
        Assert.Contains("20٪ سالانه", updatedHtml, StringComparison.Ordinal);

        var toggled = await client.PostAsync(
            "/admin/plans?handler=Toggle",
            Form(new Dictionary<string, string>
            {
                ["code"] = "growth",
                ["active"] = "false",
                ["__RequestVerificationToken"] = ExtractAntiforgeryToken(updatedHtml),
            }));
        Assert.Equal(HttpStatusCode.OK, toggled.StatusCode);
        Assert.Contains("پلن غیرفعال شد", await toggled.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        //.
        var invalid = await client.PostAsync(
            "/admin/plans?handler=Assign",
            Form(new Dictionary<string, string>
            {
                ["tenantCode"] = "demo-broker",
                ["planCode"] = "basic",
                ["billingPeriod"] = "weekly",
                ["__RequestVerificationToken"] = ExtractAntiforgeryToken(
                    await (await client.GetAsync("/admin/plans")).Content.ReadAsStringAsync()),
            }));
        Assert.Equal(HttpStatusCode.OK, invalid.StatusCode);
        Assert.Contains("دوره", await invalid.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        var assigned = await client.PostAsync(
            "/admin/plans?handler=Assign",
            Form(new Dictionary<string, string>
            {
                ["tenantCode"] = "demo-broker",
                ["planCode"] = "basic",
                ["billingPeriod"] = "yearly",
                ["__RequestVerificationToken"] = ExtractAntiforgeryToken(
                    await (await client.GetAsync("/admin/plans")).Content.ReadAsStringAsync()),
            }));
        Assert.Equal(HttpStatusCode.OK, assigned.StatusCode);
        Assert.Contains("اشتراک tenant ثبت شد", await assigned.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        // tenant.
        using var tenantClient = CreateClient(factory);
        await LoginAsync(tenantClient, factory.StaffOtp, TenantEmail, TenantPassword);
        var dashboard = await tenantClient.GetAsync("/admin");
        Assert.Equal(HttpStatusCode.OK, dashboard.StatusCode);
        var dashboardHtml = await dashboard.Content.ReadAsStringAsync();
        Assert.Contains("data-plan-usage", dashboardHtml, StringComparison.Ordinal);
        Assert.Contains("پایه", dashboardHtml, StringComparison.Ordinal);
        Assert.Contains("سالانه", dashboardHtml, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WizardLocksStepsAndActivatesTenantAfterT7()
    {
        using var factory = new InsuHubWebApplicationFactory();
        using var client = CreateClient(factory);
        await LoginAsync(client, factory.StaffOtp, PlatformEmail, PlatformPassword);

        var createPage = await client.GetAsync("/admin/tenants/create");
        var created = await client.PostAsync(
            "/admin/tenants/create",
            Form(new Dictionary<string, string>
            {
                ["Input.Code"] = "wizard-co",
                ["Input.DisplayName"] = "کارگزاری ویزارد",
                ["Input.PrimaryColor"] = "#1D4ED8",
                ["Input.SecondaryColor"] = "#F59E0B",
                ["Input.SupportPhone"] = "021-12345678",
                ["Input.Status"] = "Trial",
                ["__RequestVerificationToken"] = ExtractAntiforgeryToken(
                    await createPage.Content.ReadAsStringAsync()),
            }));
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var listHtml = await created.Content.ReadAsStringAsync();
        Assert.Contains("/admin/tenants/wizard-co/onboarding", listHtml, StringComparison.Ordinal);

        var wizard = await client.GetAsync("/admin/tenants/wizard-co/onboarding");
        Assert.Equal(HttpStatusCode.OK, wizard.StatusCode);
        var wizardHtml = await wizard.Content.ReadAsStringAsync();
        Assert.Contains("data-onboarding-step=\"1\"", wizardHtml, StringComparison.Ordinal);
        Assert.Contains("data-onboarding-step=\"8\"", wizardHtml, StringComparison.Ordinal);

        // T3 T2:.
        var locked = await client.PostAsync(
            "/admin/tenants/wizard-co/onboarding",
            Form(new Dictionary<string, string>
            {
                ["step"] = "3",
                ["companyCodes"] = "asia",
                ["__RequestVerificationToken"] = ExtractAntiforgeryToken(wizardHtml),
            }));
        Assert.Equal(HttpStatusCode.OK, locked.StatusCode);
        Assert.Contains("ابتدا مرحله قبل را تکمیل کنید", await locked.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        // T2:
        var afterT2 = await PostStepAsync(client, "wizard-co", 2, new Dictionary<string, string>
        {
            ["brandingConfirmed"] = "true",
        });
        Assert.Contains("گام T2 تکمیل شد", afterT2, StringComparison.Ordinal);

        // T3:.
        var emptyCompanies = await PostStepAsync(client, "wizard-co", 3, new Dictionary<string, string>());
        Assert.Contains("حداقل یک شرکت", emptyCompanies, StringComparison.Ordinal);

        var afterT3 = await PostStepAsync(client, "wizard-co", 3, new Dictionary<string, string>
        {
            ["companyCodes"] = "asia",
            ["ruleSetCode"] = string.Empty,
        });
        Assert.Contains("گام T3 تکمیل شد", afterT3, StringComparison.Ordinal);

        // T4:.
        var invalidPlan = await PostStepAsync(client, "wizard-co", 4, new Dictionary<string, string>
        {
            ["planCode"] = "missing-plan",
            ["billingPeriod"] = "monthly",
        });
        Assert.Contains("وجود ندارد", invalidPlan, StringComparison.Ordinal);

        var afterT4 = await PostStepAsync(client, "wizard-co", 4, new Dictionary<string, string>
        {
            ["planCode"] = "basic",
            ["billingPeriod"] = "yearly",
        });
        Assert.Contains("گام T4 تکمیل شد", afterT4, StringComparison.Ordinal);

        var afterT5 = await PostStepAsync(client, "wizard-co", 5, new Dictionary<string, string>
        {
            ["invitedAdminEmail"] = "admin@wizard-co.local",
        });
        Assert.Contains("گام T5 تکمیل شد", afterT5, StringComparison.Ordinal);

        // T6 tenant.
        var noStaff = await PostStepAsync(client, "wizard-co", 6, new Dictionary<string, string>());
        Assert.Contains("حداقل یک کاربر فعال", noStaff, StringComparison.Ordinal);

        // T8.
        var earlyActivation = await PostStepAsync(client, "wizard-co", 8, new Dictionary<string, string>());
        Assert.Contains("ابتدا مرحله قبل را تکمیل کنید", earlyActivation, StringComparison.Ordinal);

        // tenant seed.
        var seeded = await client.GetAsync("/admin/tenants/alborz/onboarding");
        Assert.Equal(HttpStatusCode.OK, seeded.StatusCode);
        Assert.Contains("aria-valuenow=\"100\"", await seeded.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    private static async Task<string> PostStepAsync(
        HttpClient client,
        string tenantCode,
        int step,
        Dictionary<string, string> fields)
    {
        var page = await client.GetAsync($"/admin/tenants/{tenantCode}/onboarding");
        var html = await page.Content.ReadAsStringAsync();
        var values = new Dictionary<string, string>(fields, StringComparer.Ordinal)
        {
            ["step"] = step.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["__RequestVerificationToken"] = ExtractAntiforgeryToken(html),
        };

        var response = await client.PostAsync($"/admin/tenants/{tenantCode}/onboarding", Form(values));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsStringAsync();
    }

    private static HttpClient CreateClient(InsuHubWebApplicationFactory factory) =>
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

using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Babimeh.Api.IntegrationTests;

public sealed class TenantManagementTests
{
    [Fact]
    public async Task PlatformAdminCanCreateTenantAndStartRedirects()
    {
        using var factory = new BabimehWebApplicationFactory();
        using var client = CreateClient(factory);

        await LoginAsync(client, factory.StaffOtp, "admin@babimeh.local", "Admin!23456");

        var createPage = await client.GetAsync("/admin/tenants/create");
        Assert.Equal(HttpStatusCode.OK, createPage.StatusCode);
        var createToken = ExtractAntiforgeryToken(await createPage.Content.ReadAsStringAsync());

        var create = await client.PostAsync("/admin/tenants/create", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Input.Code"] = "new-broker",
            ["Input.DisplayName"] = "کارگزاری جدید",
            ["Input.PrimaryColor"] = "#1D4ED8",
            ["Input.SecondaryColor"] = "#F59E0B",
            ["Input.SupportPhone"] = "021-12345678",
            ["Input.Status"] = "Active",
            ["__RequestVerificationToken"] = createToken,
        }));

        Assert.Equal(HttpStatusCode.OK, create.StatusCode);
        var tenantsHtml = await create.Content.ReadAsStringAsync();
        Assert.Contains("کارگزاری جدید", tenantsHtml, StringComparison.Ordinal);
        Assert.Contains("new-broker", tenantsHtml, StringComparison.Ordinal);

        using var anon = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var start = await anon.GetAsync("/start?broker=new-broker");
        Assert.Equal(HttpStatusCode.Redirect, start.StatusCode);
        Assert.Contains("new-broker.localhost", start.Headers.Location?.OriginalString, StringComparison.Ordinal);

        var branding = await anon.GetAsync("/api/v1/public/tenant?code=new-broker");
        Assert.Equal(HttpStatusCode.OK, branding.StatusCode);
        var brandingJson = await branding.Content.ReadAsStringAsync();
        Assert.Contains("#1D4ED8", brandingJson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PlatformAdminCanEditTenantBrandingAndStatus()
    {
        using var factory = new BabimehWebApplicationFactory();
        using var client = CreateClient(factory);

        await LoginAsync(client, factory.StaffOtp, "admin@babimeh.local", "Admin!23456");

        var editPage = await client.GetAsync("/admin/tenants/alborz/edit");
        Assert.Equal(HttpStatusCode.OK, editPage.StatusCode);
        var token = ExtractAntiforgeryToken(await editPage.Content.ReadAsStringAsync());

        var edit = await client.PostAsync("/admin/tenants/alborz/edit", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Input.Code"] = "alborz",
            ["Input.DisplayName"] = "کارگزاری البرز بروزرسانی‌شده",
            ["Input.PrimaryColor"] = "#065F46",
            ["Input.SecondaryColor"] = "#D97706",
            ["Input.SupportPhone"] = "021-99999999",
            ["Input.Status"] = "Suspended",
            ["__RequestVerificationToken"] = token,
        }));

        Assert.Equal(HttpStatusCode.OK, edit.StatusCode);
        Assert.Contains("کارگزاری البرز بروزرسانی‌شده", await edit.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        using var anon = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var start = await anon.GetAsync("/start?broker=alborz");
        Assert.Equal(HttpStatusCode.Forbidden, start.StatusCode);
    }

    [Fact]
    public async Task TenantAdminCanEditOwnBrandingButNotOthersOrCreate()
    {
        using var factory = new BabimehWebApplicationFactory();
        using var client = CreateClient(factory);

        await LoginAsync(client, factory.StaffOtp, "tenant@demo.local", "Tenant!23456");

        var create = await client.GetAsync("/admin/tenants/create");
        Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);

        var other = await client.GetAsync("/admin/tenants/alborz/edit");
        Assert.Equal(HttpStatusCode.Forbidden, other.StatusCode);

        var own = await client.GetAsync("/admin/tenants/demo-broker/edit");
        Assert.Equal(HttpStatusCode.OK, own.StatusCode);
        var token = ExtractAntiforgeryToken(await own.Content.ReadAsStringAsync());

        var save = await client.PostAsync("/admin/tenants/demo-broker/edit", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Input.Code"] = "demo-broker",
            ["Input.DisplayName"] = "دمو بروزرسانی‌شده",
            ["Input.PrimaryColor"] = "#0B7285",
            ["Input.SecondaryColor"] = "#F59E0B",
            ["Input.SupportPhone"] = "021-11111111",
            ["Input.Status"] = "Active",
            ["__RequestVerificationToken"] = token,
        }));

        Assert.Equal(HttpStatusCode.OK, save.StatusCode);

        using var anon = factory.CreateClient();
        var branding = await anon.GetAsync("/api/v1/public/tenant?code=demo-broker");
        var json = await branding.Content.ReadAsStringAsync();
        Assert.Contains("#0B7285", json, StringComparison.Ordinal);
        Assert.Contains("دمو بروزرسانی‌شده", json, StringComparison.Ordinal);
    }

    [Fact]
    public async Task InvalidBrandingIsRejected()
    {
        using var factory = new BabimehWebApplicationFactory();
        using var client = CreateClient(factory);

        await LoginAsync(client, factory.StaffOtp, "admin@babimeh.local", "Admin!23456");
        var page = await client.GetAsync("/admin/tenants/create");
        var token = ExtractAntiforgeryToken(await page.Content.ReadAsStringAsync());

        var response = await client.PostAsync("/admin/tenants/create", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Input.Code"] = "bad broker",
            ["Input.DisplayName"] = "",
            ["Input.PrimaryColor"] = "#FFFFFF",
            ["Input.SecondaryColor"] = "blue",
            ["Input.Status"] = "Active",
            ["__RequestVerificationToken"] = token,
        }));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("کد فقط می‌تواند", html, StringComparison.Ordinal);
        Assert.Contains("نام نمایشی را وارد کنید", html, StringComparison.Ordinal);
    }

    private static HttpClient CreateClient(BabimehWebApplicationFactory factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = true,
            HandleCookies = true,
        });

    private static async Task LoginAsync(HttpClient client, CapturingStaffDeviceOtpService otp, string email, string password)
    {
        var loginPage = await client.GetAsync("/admin/login");
        var html = await loginPage.Content.ReadAsStringAsync();
        var token = ExtractAntiforgeryToken(html);

        var response = await client.PostAsync(
            "/admin/login",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Input.Email"] = email,
                ["Input.Password"] = password,
                ["Input.RememberMe"] = "false",
                ["__RequestVerificationToken"] = token,
            }));

        var body = await response.Content.ReadAsStringAsync();
        if (response.RequestMessage?.RequestUri?.AbsolutePath.Contains("/admin/login/otp", StringComparison.OrdinalIgnoreCase) == true
            || body.Contains("تأیید دستگاه جدید", StringComparison.Ordinal))
        {
            var otpToken = ExtractAntiforgeryToken(body);
            response = await client.PostAsync(
                "/admin/login/otp",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["Input.Code"] = otp.LastCode ?? string.Empty,
                    ["__RequestVerificationToken"] = otpToken,
                }));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return;
        }

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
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

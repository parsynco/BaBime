using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;

namespace InsuHub.Api.IntegrationTests;

public sealed class PanelEntryTests
{
    private const string PlatformEmail = "admin@insuhub.local";
    private const string PlatformPassword = "Admin!23456";
    private const string TenantEmail = "tenant@demo.local";
    private const string TenantPassword = "Tenant!23456";

    [Fact]
    public async Task PlatformAdminSeesSuperAdminPanel()
    {
        using var factory = new InsuHubWebApplicationFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = true, HandleCookies = true });
        await LoginAsync(client, factory.StaffOtp, PlatformEmail, PlatformPassword);

        var page = await client.GetAsync("/superadmin");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        var html = await page.Content.ReadAsStringAsync();
        Assert.Contains("Super Admin", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TenantAdminSeesTenantPanel()
    {
        using var factory = new InsuHubWebApplicationFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = true, HandleCookies = true });
        await LoginAsync(client, factory.StaffOtp, TenantEmail, TenantPassword);

        var page = await client.GetAsync("/tenant");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        var html = await page.Content.ReadAsStringAsync();
        Assert.Contains("پنل کارگزاری", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DiscountTransferRequiresCustomerAuth()
    {
        using var factory = new InsuHubWebApplicationFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });

        var page = await client.GetAsync("/app/discount-transfer");
        // either 401 (authorize) or redirect to login
        Assert.True(page.StatusCode == HttpStatusCode.Unauthorized || page.StatusCode == HttpStatusCode.Redirect || page.StatusCode == HttpStatusCode.Found,
            $"Expected auth gate, got {page.StatusCode}");
    }

    private static async Task LoginAsync(HttpClient client, CapturingStaffDeviceOtpService otp, string email, string password)
    {
        var loginPage = await client.GetAsync("/admin/login");
        var html = await loginPage.Content.ReadAsStringAsync();
        var response = await client.PostAsync("/admin/login", new FormUrlEncodedContent(new Dictionary<string, string>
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
            response = await client.PostAsync("/admin/login/otp", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Input.Code"] = otp.LastCode ?? string.Empty,
                ["__RequestVerificationToken"] = ExtractAntiforgeryToken(body),
            }));
        }
    }

    private static string ExtractAntiforgeryToken(string html)
    {
        var match = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"", RegexOptions.CultureInvariant);
        return match.Success ? match.Groups[1].Value : string.Empty;
    }
}
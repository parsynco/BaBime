using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;

namespace InsuHub.Api.IntegrationTests;

public sealed class StaffAuthTests
{
    [Fact]
    public async Task AnonymousAdminRequestRedirectsToLogin()
    {
        using var factory = new InsuHubWebApplicationFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true,
        });

        var response = await client.GetAsync("/admin");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains(
            "/admin/login",
            response.Headers.Location?.OriginalString,
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task PlatformAdminCanOpenTenantsAndAudit()
    {
        using var factory = new InsuHubWebApplicationFactory();
        using var client = CreateClient(factory);

        var login = await LoginAsync(client, factory.StaffOtp, "admin@insuhub.local", "Admin!23456");
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        var dashboard = await client.GetAsync("/admin");
        Assert.Equal(HttpStatusCode.OK, dashboard.StatusCode);
        Assert.Contains(
            "داشبورد مدیریت",
            await dashboard.Content.ReadAsStringAsync(),
            StringComparison.Ordinal);

        var tenants = await client.GetAsync("/admin/tenants");
        Assert.Equal(HttpStatusCode.OK, tenants.StatusCode);
        Assert.Contains(
            "کارگزاری البرز",
            await tenants.Content.ReadAsStringAsync(),
            StringComparison.Ordinal);

        var audit = await client.GetAsync("/admin/audit");
        Assert.Equal(HttpStatusCode.OK, audit.StatusCode);
        var auditHtml = await audit.Content.ReadAsStringAsync();
        Assert.Contains("staff.login.succeeded", auditHtml, StringComparison.Ordinal);
        Assert.Contains("admin@insuhub.local", auditHtml, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TenantAdminIsDeniedTenantsAndSeesOnlyOwnAudit()
    {
        using var factory = new InsuHubWebApplicationFactory();
        using var client = CreateClient(factory);

        var login = await LoginAsync(client, factory.StaffOtp, "tenant@demo.local", "Tenant!23456");
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        var tenants = await client.GetAsync("/admin/tenants");
        Assert.Equal(HttpStatusCode.Forbidden, tenants.StatusCode);
        Assert.Contains(
            "دسترسی به این بخش مجاز نیست",
            await tenants.Content.ReadAsStringAsync(),
            StringComparison.Ordinal);

        var audit = await client.GetAsync("/admin/audit");
        Assert.Equal(HttpStatusCode.OK, audit.StatusCode);
        var auditHtml = await audit.Content.ReadAsStringAsync();
        Assert.Contains("tenant@demo.local", auditHtml, StringComparison.Ordinal);
        Assert.DoesNotContain("admin@insuhub.local", auditHtml, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WrongPasswordDoesNotCreateSession()
    {
        using var factory = new InsuHubWebApplicationFactory();
        using var client = CreateClient(factory);

        var response = await LoginAsync(client, factory.StaffOtp, "admin@insuhub.local", "Wrong!23456");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(
            "نادرست",
            await response.Content.ReadAsStringAsync(),
            StringComparison.Ordinal);

        var admin = await client.GetAsync("/admin");
        Assert.Equal(HttpStatusCode.OK, admin.StatusCode);
        Assert.Contains(
            "ورود به پنل مدیریت",
            await admin.Content.ReadAsStringAsync(),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task LogoutEndsTheSession()
    {
        using var factory = new InsuHubWebApplicationFactory();
        using var client = CreateClient(factory);

        await LoginAsync(client, factory.StaffOtp, "admin@insuhub.local", "Admin!23456");
        var dashboard = await client.GetAsync("/admin");
        var token = ExtractAntiforgeryToken(await dashboard.Content.ReadAsStringAsync());

        var logout = await client.PostAsync(
            "/admin/logout",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = token,
            }));

        Assert.Equal(HttpStatusCode.OK, logout.StatusCode);
        Assert.Contains(
            "ورود به پنل مدیریت",
            await logout.Content.ReadAsStringAsync(),
            StringComparison.Ordinal);

        var admin = await client.GetAsync("/admin");
        Assert.Equal(HttpStatusCode.OK, admin.StatusCode);
        Assert.Contains(
            "ورود به پنل مدیریت",
            await admin.Content.ReadAsStringAsync(),
            StringComparison.Ordinal);
    }

    private static HttpClient CreateClient(InsuHubWebApplicationFactory factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = true,
            HandleCookies = true,
        });

    private static async Task<HttpResponseMessage> LoginAsync(
        HttpClient client,
        CapturingStaffDeviceOtpService otp,
        string email,
        string password)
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
        }

        return response;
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

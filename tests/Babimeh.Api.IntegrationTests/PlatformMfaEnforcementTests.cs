using System.Net;
using System.Text.RegularExpressions;
using Babimeh.Application.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Babimeh.Api.IntegrationTests;

/// <summary>FR-AUTH-006: platform admins cannot use the panel before TOTP enrollment.</summary>
public sealed class PlatformMfaEnforcementTests
{
    private const string Email = "admin@babimeh.local";
    private const string Password = "Admin!23456";

    [Fact]
    public async Task PlatformAdminMustEnrollBeforeOpeningOtherAdminPages()
    {
        using var factory = new EnforcedMfaWebApplicationFactory();
        using var client = CreateClient(factory);

        var login = await SubmitPasswordAsync(client);

        Assert.Equal("/admin/security", login.RequestMessage?.RequestUri?.AbsolutePath);
        Assert.Equal("?required=1", login.RequestMessage?.RequestUri?.Query);
        Assert.Contains("ورود دو مرحله‌ای الزامی است", await login.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        var tenants = await client.GetAsync("/admin/tenants");
        Assert.Equal("/admin/security", tenants.RequestMessage?.RequestUri?.AbsolutePath);

        var page = await client.GetStringAsync("/admin/security");
        var begin = await client.PostAsync(
            "/admin/security?handler=Begin",
            Form("__RequestVerificationToken", ExtractAntiforgeryToken(page)));
        var setup = await begin.Content.ReadAsStringAsync();
        var secret = HiddenValue(setup, "PendingSecret");
        var recoveryCodes = WebUtility.HtmlDecode(HiddenValue(setup, "PendingRecoveryCodes"));
        var enabled = await client.PostAsync(
            "/admin/security?handler=Enable",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["PendingSecret"] = secret,
                ["PendingRecoveryCodes"] = recoveryCodes,
                ["Setup.Code"] = TotpTestCodes.Compute(secret, DateTimeOffset.UtcNow),
                ["__RequestVerificationToken"] = ExtractAntiforgeryToken(setup),
            }));

        Assert.Equal("/admin/security", enabled.RequestMessage?.RequestUri?.AbsolutePath);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/admin")).StatusCode);

        var disable = await client.PostAsync(
            "/admin/security?handler=Disable",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Disable.Code"] = "000000",
                ["__RequestVerificationToken"] = ExtractAntiforgeryToken(
                    await client.GetStringAsync("/admin/security")),
            }));
        Assert.Contains(
            "الزامی است و قابل غیرفعال‌سازی نیست",
            await disable.Content.ReadAsStringAsync(),
            StringComparison.Ordinal);

        using var scope = factory.Services.CreateScope();
        var admin = await scope.ServiceProvider.GetRequiredService<IStaffDirectory>()
            .FindByEmailAsync(Email);
        Assert.NotNull(admin);
        Assert.True(admin.IsTotpEnabled);
    }

    [Fact]
    public async Task SsoEndpointIsAbsentWhenSsoIsDisabled()
    {
        using var factory = new BabimehWebApplicationFactory();
        using var client = CreateClient(factory);

        var response = await client.GetAsync("/admin/sso");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);

        var login = await client.GetStringAsync("/admin/login");
        Assert.DoesNotContain("/admin/sso", login, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/admin/tenants", "/admin/tenants")]
    [InlineData("//evil.example", "/admin")]
    [InlineData("https://evil.example", "/admin")]
    [InlineData("", "/admin")]
    public void SsoReturnUrlsStayLocal(string value, string expected)
    {
        Assert.Equal(expected, Babimeh.Web.Auth.StaffRedirects.LocalOrAdmin(value));
    }

    private static HttpClient CreateClient(BabimehWebApplicationFactory factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = true,
            HandleCookies = true,
        });

    private static async Task<HttpResponseMessage> SubmitPasswordAsync(HttpClient client)
    {
        var loginPage = await client.GetStringAsync("/admin/login");
        return await client.PostAsync(
            "/admin/login",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Input.Email"] = Email,
                ["Input.Password"] = Password,
                ["Input.RememberMe"] = "false",
                ["__RequestVerificationToken"] = ExtractAntiforgeryToken(loginPage),
            }));
    }

    private static FormUrlEncodedContent Form(string key, string value) =>
        new(new Dictionary<string, string> { [key] = value });

    private static string HiddenValue(string html, string name)
    {
        var match = Regex.Match(
            html,
            $"name=\"{name}\"[^>]*value=\"([^\"]*)\"",
            RegexOptions.CultureInvariant);
        Assert.True(match.Success, $"Hidden field {name} was not rendered.");
        return match.Groups[1].Value;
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

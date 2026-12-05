using System.Net;
using System.Text.RegularExpressions;
using InsuHub.Application.Identity;
using InsuHub.Domain.Identity;
using InsuHub.Infrastructure.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace InsuHub.Api.IntegrationTests;

/// <summary>FR-AUTH-006: platform TOTP login and single-use recovery codes.</summary>
public sealed class StaffTotpLoginTests
{
    private const string Email = "admin@insuhub.local";
    private const string Password = "Admin!23456";

    [Fact]
    public void TotpMatchesRfc6238Sha256Vectors()
    {
        const string secret = "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQGEZA";
        var service = new StaffTotpService();
        var vectors = new (long Seconds, string Code)[]
        {
            (59, "119246"),
            (1_111_111_109, "084774"),
            (1_111_111_111, "062674"),
            (1_234_567_890, "819424"),
            (2_000_000_000, "698825"),
            (20_000_000_000, "737706"),
        };

        foreach (var (seconds, code) in vectors)
        {
            Assert.True(service.VerifyCode(secret, code, DateTimeOffset.FromUnixTimeSeconds(seconds)));
        }

        Assert.False(service.VerifyCode(secret, "000000", DateTimeOffset.FromUnixTimeSeconds(59)));
    }

    [Fact]
    public async Task PlatformAdminSignsInWithTotp()
    {
        using var factory = new InsuHubWebApplicationFactory();
        using var client = CreateClient(factory);
        var (secret, _) = await EnableTotpAsync(factory);

        var passwordPage = await SubmitPasswordAsync(client);

        Assert.Contains("تأیید دو مرحله‌ای", await passwordPage.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        var token = ExtractAntiforgeryToken(await passwordPage.Content.ReadAsStringAsync());
        var response = await client.PostAsync(
            "/admin/login/totp",
            Form("Input.Code", TotpTestCodes.Compute(secret, DateTimeOffset.UtcNow), token));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("/admin", response.RequestMessage?.RequestUri?.AbsolutePath);
        Assert.Contains("داشبورد مدیریت", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        var audit = await client.GetStringAsync("/admin/audit");
        Assert.Contains("staff.login.totp_verified", audit, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RecoveryCodeCanOnlyBeUsedOnce()
    {
        using var factory = new InsuHubWebApplicationFactory();
        using var firstClient = CreateClient(factory);
        var (_, recoveryCodes) = await EnableTotpAsync(factory);

        await SubmitPasswordAsync(firstClient);
        var totpPage = await firstClient.GetStringAsync("/admin/login/totp");
        var response = await firstClient.PostAsync(
            "/admin/login/totp",
            Form("Input.Code", recoveryCodes[0], ExtractAntiforgeryToken(totpPage)));

        Assert.Equal("/admin", response.RequestMessage?.RequestUri?.AbsolutePath);

        using var secondClient = CreateClient(factory);
        var secondPassword = await SubmitPasswordAsync(secondClient);
        var secondTotpPage = await secondPassword.Content.ReadAsStringAsync();
        var replay = await secondClient.PostAsync(
            "/admin/login/totp",
            Form("Input.Code", recoveryCodes[0], ExtractAntiforgeryToken(secondTotpPage)));

        Assert.Contains("نادرست", await replay.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.NotEqual("/admin", replay.RequestMessage?.RequestUri?.AbsolutePath);
    }

    [Fact]
    public async Task SecurityPageEnrollmentActivatesTotpAndIssuesRecoveryCodes()
    {
        using var factory = new InsuHubWebApplicationFactory();
        using var client = CreateClient(factory);
        await LoginWithOtpAsync(client, factory);

        var page = await client.GetStringAsync("/admin/security");
        Assert.Contains("ورود دو مرحله‌ای", page, StringComparison.Ordinal);
        var begin = await client.PostAsync(
            "/admin/security?handler=Begin",
            Form("__RequestVerificationToken", ExtractAntiforgeryToken(page)));
        var setup = await begin.Content.ReadAsStringAsync();
        Assert.Contains("کلید را در برنامه احراز هویت ثبت کنید", setup, StringComparison.Ordinal);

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

        Assert.Equal(HttpStatusCode.OK, enabled.StatusCode);
        using var scope = factory.Services.CreateScope();
        var admin = await scope.ServiceProvider.GetRequiredService<IStaffDirectory>().FindByEmailAsync(Email);
        Assert.NotNull(admin);
        Assert.True(admin.IsTotpEnabled);
        Assert.Equal(8, admin.TotpRecoveryCodeHashes.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
        Assert.Contains("کدهای بازیابی شما", await enabled.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    private static async Task LoginWithOtpAsync(HttpClient client, InsuHubWebApplicationFactory factory)
    {
        var password = await SubmitPasswordAsync(client);
        var body = await password.Content.ReadAsStringAsync();
        var otp = await client.PostAsync(
            "/admin/login/otp",
            Form("Input.Code", factory.StaffOtp.LastCode ?? string.Empty, ExtractAntiforgeryToken(body)));
        Assert.Equal(HttpStatusCode.OK, otp.StatusCode);
        Assert.Equal("/admin", otp.RequestMessage?.RequestUri?.AbsolutePath);
    }

    private static string HiddenValue(string html, string name)
    {
        var match = Regex.Match(
            html,
            $"name=\"{name}\"[^>]*value=\"([^\"]*)\"",
            RegexOptions.CultureInvariant);
        Assert.True(match.Success, $"Hidden field {name} was not rendered.");
        return match.Groups[1].Value;
    }

    private static async Task<(string Secret, IReadOnlyList<string> RecoveryCodes)> EnableTotpAsync(
        InsuHubWebApplicationFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        var staff = scope.ServiceProvider.GetRequiredService<IStaffDirectory>();
        var totp = scope.ServiceProvider.GetRequiredService<IStaffTotpService>();
        var admin = await staff.FindByEmailAsync(Email);
        Assert.NotNull(admin);

        var secret = totp.GenerateSecret();
        var recoveryCodes = totp.GenerateRecoveryCodes();
        admin.EnableTotp(
            secret,
            recoveryCodes.Select(code => totp.HashRecoveryCode(admin.Id, code)).ToArray(),
            DateTimeOffset.UtcNow);
        Assert.True(await staff.UpdateAsync(admin));

        return (secret, recoveryCodes);
    }

    private static async Task<HttpResponseMessage> SubmitPasswordAsync(HttpClient client)
    {
        var loginPage = await client.GetStringAsync("/admin/login");
        return await client.PostAsync(
            "/admin/login",
            Form("Input.Email", Email)
                .Add("Input.Password", Password)
                .Add("Input.RememberMe", "false")
                .Add("__RequestVerificationToken", ExtractAntiforgeryToken(loginPage)));
    }

    private static FormUrlEncodedContent Form(string key, string value, string token) =>
        new(new Dictionary<string, string>
        {
            [key] = value,
            ["__RequestVerificationToken"] = token,
        });

    private static DictionaryForm Form(string key, string value) => new(key, value);

    private static HttpClient CreateClient(InsuHubWebApplicationFactory factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = true,
            HandleCookies = true,
        });

    private static string ExtractAntiforgeryToken(string html)
    {
        var match = Regex.Match(
            html,
            "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"",
            RegexOptions.CultureInvariant);
        Assert.True(match.Success, "Antiforgery token was not rendered.");
        return match.Groups[1].Value;
    }

    public sealed class DictionaryForm(string key, string value)
    {
        private readonly Dictionary<string, string> _values = new() { [key] = value };

        public DictionaryForm Add(string name, string item)
        {
            _values[name] = item;
            return this;
        }

        public static implicit operator FormUrlEncodedContent(DictionaryForm form) => new(form._values);
    }
}

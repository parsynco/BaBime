using System.Net;
using System.Text.RegularExpressions;
using Babimeh.Application.Identity;
using Babimeh.Domain.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Babimeh.Api.IntegrationTests;

/// <summary>
/// FR-AUTH-005: /.
/// </summary>
public sealed class StaffSessionRevocationTests
{
    private const string TenantAdminEmail = "tenant@demo.local";
    private const string TenantAdminPassword = "Tenant!23456";
    private const string PlatformAdminEmail = "admin@babimeh.local";
    private const string PlatformAdminPassword = "Admin!23456";

    [Fact]
    public async Task SuspendedTenantAdminLosesSessionOnNextRequest()
    {
        using var factory = new BabimehWebApplicationFactory();
        using var client = CreateClient(factory);
        await LoginAsync(client, factory.StaffOtp, TenantAdminEmail, TenantAdminPassword);

        var dashboard = await client.GetAsync("/admin");
        Assert.Equal(HttpStatusCode.OK, dashboard.StatusCode);
        Assert.Equal("/admin", dashboard.RequestMessage?.RequestUri?.AbsolutePath);

        var user = await LoadAsync(factory, TenantAdminEmail);
        user.Suspend();
        Assert.True(await UpdateAsync(factory, user));

        var blocked = await client.GetAsync("/admin");
        Assert.Equal(HttpStatusCode.OK, blocked.StatusCode);
        Assert.Equal("/admin/login", blocked.RequestMessage?.RequestUri?.AbsolutePath);

        //.
        user.Activate();
        Assert.True(await UpdateAsync(factory, user));

        var stillBlocked = await client.GetAsync("/admin");
        Assert.Equal("/admin/login", stillBlocked.RequestMessage?.RequestUri?.AbsolutePath);
    }

    [Fact]
    public async Task DeletedPlatformAdminLosesSessionAndHealthySessionKeepsWorking()
    {
        using var factory = new BabimehWebApplicationFactory();
        using var tenantClient = CreateClient(factory);
        await LoginAsync(tenantClient, factory.StaffOtp, TenantAdminEmail, TenantAdminPassword);

        //.
        Assert.Equal(HttpStatusCode.OK, (await tenantClient.GetAsync("/admin/users")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await tenantClient.GetAsync("/admin/audit")).StatusCode);

        string platformEmail = $"temp.platform.{Guid.NewGuid():N}@babimeh.local";
        Guid platformId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var directory = scope.ServiceProvider.GetRequiredService<IStaffDirectory>();
            var hasher = scope.ServiceProvider.GetRequiredService<IStaffPasswordHasher>();
            var created = StaffUser.Create(
                platformEmail,
                "مدیر موقت",
                hasher.Hash(PlatformAdminPassword),
                StaffRoles.PlatformAdmin,
                tenantCode: null,
                StaffUserStatus.Active);
            await directory.AddAsync(created);
            platformId = created.Id;
        }

        using var platformClient = CreateClient(factory);
        await LoginAsync(platformClient, factory.StaffOtp, platformEmail, PlatformAdminPassword);
        Assert.Equal(HttpStatusCode.OK, (await platformClient.GetAsync("/admin")).StatusCode);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var directory = scope.ServiceProvider.GetRequiredService<IStaffDirectory>();
            Assert.True(await directory.DeleteAsync(platformId));
        }

        var blocked = await platformClient.GetAsync("/admin");
        Assert.Equal("/admin/login", blocked.RequestMessage?.RequestUri?.AbsolutePath);
    }

    private static async Task<StaffUser> LoadAsync(
        BabimehWebApplicationFactory factory,
        string email)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var directory = scope.ServiceProvider.GetRequiredService<IStaffDirectory>();
        var user = await directory.FindByEmailAsync(email);
        Assert.NotNull(user);
        return user;
    }

    private static async Task<bool> UpdateAsync(
        BabimehWebApplicationFactory factory,
        StaffUser user)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var directory = scope.ServiceProvider.GetRequiredService<IStaffDirectory>();
        return await directory.UpdateAsync(user);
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
        if (response.RequestMessage?.RequestUri?.AbsolutePath.Contains("/admin/login/otp", StringComparison.OrdinalIgnoreCase) == true
            || body.Contains("تأیید دستگاه جدید", StringComparison.Ordinal))
        {
            response = await client.PostAsync(
                "/admin/login/otp",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["Input.Code"] = otp.LastCode ?? string.Empty,
                    ["__RequestVerificationToken"] = ExtractAntiforgeryToken(body),
                }));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain("ایمیل یا رمز عبور نادرست", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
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

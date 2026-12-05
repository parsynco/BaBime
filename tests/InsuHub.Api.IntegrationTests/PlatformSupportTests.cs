using System.Net;
using System.Security.Claims;
using System.Text.RegularExpressions;
using InsuHub.Application.Identity;
using InsuHub.Domain.Identity;
using InsuHub.Infrastructure.Auditing;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace InsuHub.Api.IntegrationTests;

/// <summary>FR-RBAC-008 / FR-ADM-007 platform support is read-only and every view is audited.</summary>
public sealed class PlatformSupportTests
{
    private const string Password = "Support!23456";

    [Fact]
    public async Task PlatformSupportCanBrowseCasesButCannotManageAccounts()
    {
        using var factory = new InsuHubWebApplicationFactory();
        var email = await CreateSupportUserAsync(factory);
        using var client = CreateClient(factory);
        await LoginAsync(client, factory, email);

        var support = await client.GetAsync("/admin/support");
        Assert.Equal(HttpStatusCode.OK, support.StatusCode);
        var html = await support.Content.ReadAsStringAsync();
        Assert.Contains("فقط مشاهده", html, StringComparison.Ordinal);

        var accounts = await client.GetAsync("/admin/platform-users");
        Assert.Equal("/admin/denied", accounts.RequestMessage?.RequestUri?.AbsolutePath);

        await using var scope = factory.Services.CreateAsyncScope();
        var audit = scope.ServiceProvider.GetRequiredService<InMemoryAuditStore>().Snapshot();
        Assert.Contains(
            audit,
            record => record.Action == "support.tenant_view"
                && string.Equals(record.ActorEmail, email, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task PlatformAdminCanInviteSupportAccount()
    {
        using var factory = new InsuHubWebApplicationFactory();
        await using var scope = factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IPlatformUserService>();
        var actorId = Guid.NewGuid();

        var result = await service.InviteAsync(
            new PlatformUserInviteCommand(
                $"support.{Guid.NewGuid():N}@insuhub.local",
                "پشتیبان جدید",
                StaffRoles.PlatformSupport,
                new StaffActor(actorId, "مدیر پلتفرم", "admin@insuhub.local")));

        Assert.True(result.Succeeded);
        Assert.NotNull(result.InviteToken);
        Assert.Equal(StaffRoles.PlatformSupport, result.User?.Role);
        Assert.Null(result.User?.TenantCode);

        var accessor = scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>();
        accessor.HttpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.Role, StaffRoles.PlatformAdmin)],
                authenticationType: "test")),
        };

        var listed = await service.ListAsync();
        Assert.Contains(listed, user => user.Id == result.User!.Id);
    }

    private static async Task<string> CreateSupportUserAsync(InsuHubWebApplicationFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var directory = scope.ServiceProvider.GetRequiredService<IStaffDirectory>();
        var hasher = scope.ServiceProvider.GetRequiredService<IStaffPasswordHasher>();
        var email = $"support.{Guid.NewGuid():N}@insuhub.local";
        var user = StaffUser.Create(
            email,
            "پشتیبان آزمون",
            hasher.Hash(Password),
            StaffRoles.PlatformSupport,
            tenantCode: null,
            StaffUserStatus.Active);
        await directory.AddAsync(user);
        return email;
    }

    private static HttpClient CreateClient(InsuHubWebApplicationFactory factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = true,
            HandleCookies = true,
        });

    private static async Task LoginAsync(
        HttpClient client,
        InsuHubWebApplicationFactory factory,
        string email)
    {
        var loginPage = await client.GetAsync("/admin/login");
        var html = await loginPage.Content.ReadAsStringAsync();
        var response = await client.PostAsync(
            "/admin/login",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Input.Email"] = email,
                ["Input.Password"] = Password,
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
                    ["Input.Code"] = factory.StaffOtp.LastCode ?? string.Empty,
                    ["__RequestVerificationToken"] = ExtractAntiforgeryToken(body),
                }));
        }

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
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

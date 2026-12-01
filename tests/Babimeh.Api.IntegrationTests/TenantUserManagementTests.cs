using System.Net;
using System.Text.RegularExpressions;
using Babimeh.Application.Identity;
using Babimeh.Domain.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Babimeh.Api.IntegrationTests;

/// <summary>S10: / (FR-TNT-001/002/006).</summary>
public sealed class TenantUserManagementTests
{
    private const string TenantAdminEmail = "tenant@demo.local";
    private const string TenantAdminPassword = "Tenant!23456";
    private const string NewExpertEmail = "expert1@demo.local";
    private const string NewExpertPassword = "Expert!23456";

    [Fact]
    public async Task TenantAdminCanInviteAndInvitedUserAcceptsAndLogsIn()
    {
        using var factory = new BabimehWebApplicationFactory();
        using var admin = CreateClient(factory);
        await LoginAsync(admin, factory.StaffOtp, TenantAdminEmail, TenantAdminPassword);

        var invitePath = await InviteAsync(admin, NewExpertEmail, "کارشناس جدید", StaffRoles.IssuanceExpert);
        Assert.Contains("token=", invitePath, StringComparison.Ordinal);

        using var guest = CreateClient(factory);
        var acceptPage = await guest.GetAsync(invitePath);
        Assert.Equal(HttpStatusCode.OK, acceptPage.StatusCode);
        var acceptHtml = await acceptPage.Content.ReadAsStringAsync();
        Assert.Contains(NewExpertEmail, acceptHtml, StringComparison.Ordinal);

        var accept = await guest.PostAsync(invitePath, Form(new Dictionary<string, string>
        {
            ["Token"] = TokenFromPath(invitePath),
            ["Input.Password"] = NewExpertPassword,
            ["Input.ConfirmPassword"] = NewExpertPassword,
            ["__RequestVerificationToken"] = ExtractAntiforgeryToken(acceptHtml),
        }));
        Assert.Equal(HttpStatusCode.OK, accept.StatusCode);
        var acceptedHtml = await accept.Content.ReadAsStringAsync();
        Assert.Contains("حساب شما فعال شد", acceptedHtml, StringComparison.Ordinal);

        // single-use.
        var replay = await guest.GetAsync(invitePath);
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.Contains("لینک دعوت معتبر نیست", await replay.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        using var expert = CreateClient(factory);
        await LoginAsync(expert, factory.StaffOtp, NewExpertEmail, NewExpertPassword);

        var dashboard = await expert.GetAsync("/admin");
        Assert.Equal(HttpStatusCode.OK, dashboard.StatusCode);
        Assert.Contains("پرونده‌های امروز", await dashboard.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        //.
        var users = await expert.GetAsync("/admin/users");
        Assert.Equal(HttpStatusCode.Forbidden, users.StatusCode);
    }

    [Fact]
    public async Task TenantAdminCannotActOnSelfAndSuspendedUserCannotLogIn()
    {
        using var factory = new BabimehWebApplicationFactory();
        using var admin = CreateClient(factory);
        await LoginAsync(admin, factory.StaffOtp, TenantAdminEmail, TenantAdminPassword);

        var page = await admin.GetAsync("/admin/users");
        var html = await page.Content.ReadAsStringAsync();
        var adminId = FindUserId(html, TenantAdminEmail);

        var selfSuspend = await admin.PostAsync(
            "/admin/users?handler=Suspend",
            Form(new Dictionary<string, string>
            {
                ["id"] = adminId.ToString(),
                ["__RequestVerificationToken"] = ExtractAntiforgeryToken(html),
            }));
        Assert.Equal(HttpStatusCode.OK, selfSuspend.StatusCode);
        Assert.Contains(
            "حساب خودتان",
            await selfSuspend.Content.ReadAsStringAsync(),
            StringComparison.Ordinal);

        var invitePath = await InviteAsync(admin, NewExpertEmail, "کارشناس جدید", StaffRoles.IssuanceExpert);
        await AcceptInviteAsync(factory, invitePath, NewExpertPassword);

        var refreshed = await admin.GetAsync("/admin/users");
        var refreshedHtml = await refreshed.Content.ReadAsStringAsync();
        var expertId = FindUserId(refreshedHtml, NewExpertEmail);

        var suspend = await admin.PostAsync(
            "/admin/users?handler=Suspend",
            Form(new Dictionary<string, string>
            {
                ["id"] = expertId.ToString(),
                ["__RequestVerificationToken"] = ExtractAntiforgeryToken(refreshedHtml),
            }));
        Assert.Equal(HttpStatusCode.OK, suspend.StatusCode);
        Assert.Contains("تعلیق شد", await suspend.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        using var expert = CreateClient(factory);
        var loginPage = await expert.GetAsync("/admin/login");
        var login = await expert.PostAsync(
            "/admin/login",
            Form(new Dictionary<string, string>
            {
                ["Input.Email"] = NewExpertEmail,
                ["Input.Password"] = NewExpertPassword,
                ["Input.RememberMe"] = "false",
                ["__RequestVerificationToken"] = ExtractAntiforgeryToken(await loginPage.Content.ReadAsStringAsync()),
            }));
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.Contains(
            "ایمیل یا رمز عبور نادرست است",
            await login.Content.ReadAsStringAsync(),
            StringComparison.Ordinal);

        //.
        var activate = await admin.PostAsync(
            "/admin/users?handler=Activate",
            Form(new Dictionary<string, string>
            {
                ["id"] = expertId.ToString(),
                ["__RequestVerificationToken"] = ExtractAntiforgeryToken(
                    await (await admin.GetAsync("/admin/users")).Content.ReadAsStringAsync()),
            }));
        Assert.Equal(HttpStatusCode.OK, activate.StatusCode);
        Assert.Contains("فعال شد", await activate.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        var filtered = await admin.GetAsync("/admin/audit?action=staff.suspended");
        Assert.Equal(HttpStatusCode.OK, filtered.StatusCode);
        var filteredHtml = await filtered.Content.ReadAsStringAsync();
        Assert.Contains("staff.suspended", filteredHtml, StringComparison.Ordinal);
        Assert.DoesNotContain("staff.activated</p>", filteredHtml, StringComparison.Ordinal);

        var byActor = await admin.GetAsync("/admin/audit?actor=tenant%40demo.local");
        Assert.Equal(HttpStatusCode.OK, byActor.StatusCode);
        var byActorHtml = await byActor.Content.ReadAsStringAsync();
        Assert.Contains("tenant@demo.local", byActorHtml, StringComparison.Ordinal);
        Assert.DoesNotContain("staff.invite_accepted</p>", byActorHtml, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DashboardShowsOperationalMetricsForTenantOnly()
    {
        using var factory = new BabimehWebApplicationFactory();

        using var tenantClient = CreateClient(factory);
        await LoginAsync(tenantClient, factory.StaffOtp, TenantAdminEmail, TenantAdminPassword);
        var tenantDashboard = await tenantClient.GetAsync("/admin");
        Assert.Equal(HttpStatusCode.OK, tenantDashboard.StatusCode);
        var tenantHtml = await tenantDashboard.Content.ReadAsStringAsync();
        Assert.Contains("پرونده‌های امروز", tenantHtml, StringComparison.Ordinal);
        Assert.Contains("نرخ تبدیل ۳۰ روزه", tenantHtml, StringComparison.Ordinal);
        Assert.Contains("پرونده‌های معلق", tenantHtml, StringComparison.Ordinal);
        Assert.Contains("مصرف پلن", tenantHtml, StringComparison.Ordinal);
        Assert.Contains("data-plan-usage", tenantHtml, StringComparison.Ordinal);
        // Plan usage.
        Assert.Contains("پلنی به این کارگزاری تخصیص داده نشده است.", tenantHtml, StringComparison.Ordinal);

        using var platformClient = CreateClient(factory);
        await LoginAsync(platformClient, factory.StaffOtp, "admin@babimeh.local", "Admin!23456");
        var platformDashboard = await platformClient.GetAsync("/admin");
        Assert.Equal(HttpStatusCode.OK, platformDashboard.StatusCode);
        var platformHtml = await platformDashboard.Content.ReadAsStringAsync();
        Assert.Contains("نمای پلتفرم", platformHtml, StringComparison.Ordinal);
        Assert.DoesNotContain("نرخ تبدیل ۳۰ روزه", platformHtml, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ServiceEnforcesTenantIsolationRolesAndLastAdministrator()
    {
        using var factory = new BabimehWebApplicationFactory();
        using var scope = factory.Services.CreateScope();
        var directory = scope.ServiceProvider.GetRequiredService<IStaffDirectory>();
        var service = scope.ServiceProvider.GetRequiredService<ITenantUserService>();

        var admin = await directory.FindByEmailAsync(TenantAdminEmail);
        Assert.NotNull(admin);
        var actor = new StaffActor(admin.Id, admin.DisplayName, admin.Email);

        var invited = await service.InviteAsync(
            new StaffInviteCommand("demo-broker", "isolation@demo.local", "کاربر ایزوله", StaffRoles.IssuanceExpert, actor));
        Assert.True(invited.Succeeded, invited.ErrorMessage);
        Assert.NotNull(invited.User);

        var crossTenant = await service.SuspendAsync(
            new StaffUserActionCommand("alborz", invited.User.Id, actor));
        Assert.Equal(StaffManagementFailure.NotFound, crossTenant.Failure);

        var duplicate = await service.InviteAsync(
            new StaffInviteCommand("demo-broker", "isolation@demo.local", "تکراری", StaffRoles.IssuanceExpert, actor));
        Assert.Equal(StaffManagementFailure.DuplicateEmail, duplicate.Failure);

        var platformRole = await service.InviteAsync(
            new StaffInviteCommand("demo-broker", "platform2@demo.local", "پلتفرم", StaffRoles.PlatformAdmin, actor));
        Assert.Equal(StaffManagementFailure.InvalidInput, platformRole.Failure);

        var selfAction = await service.SuspendAsync(
            new StaffUserActionCommand("demo-broker", admin.Id, actor));
        Assert.Equal(StaffManagementFailure.Forbidden, selfAction.Failure);

        //.
        var stranger = new StaffActor(Guid.NewGuid(), "ناشناس", "stranger@example.test");
        var lastAdmin = await service.DeleteAsync(
            new StaffUserActionCommand("demo-broker", admin.Id, stranger));
        Assert.Equal(StaffManagementFailure.LastAdministrator, lastAdmin.Failure);

        var demoTenantUsers = await service.ListAsync("demo-broker");
        Assert.DoesNotContain(demoTenantUsers, user => user.TenantCode != "demo-broker");
        Assert.DoesNotContain(await service.ListAsync("alborz"), user => user.Email == TenantAdminEmail);
    }

    private static async Task<string> InviteAsync(
        HttpClient admin,
        string email,
        string displayName,
        string role)
    {
        var page = await admin.GetAsync("/admin/users");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        var html = await page.Content.ReadAsStringAsync();

        var response = await admin.PostAsync(
            "/admin/users?handler=Invite",
            Form(new Dictionary<string, string>
            {
                ["Input.Email"] = email,
                ["Input.DisplayName"] = displayName,
                ["Input.Role"] = role,
                ["__RequestVerificationToken"] = ExtractAntiforgeryToken(html),
            }));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        var match = Regex.Match(body, "/admin/invite\\?token=[A-Za-z0-9_-]+", RegexOptions.CultureInvariant);
        Assert.True(match.Success, "Invite link was not rendered.");
        return match.Value;
    }

    private static async Task AcceptInviteAsync(
        BabimehWebApplicationFactory factory,
        string invitePath,
        string password)
    {
        using var guest = CreateClient(factory);
        var page = await guest.GetAsync(invitePath);
        var html = await page.Content.ReadAsStringAsync();
        var response = await guest.PostAsync(invitePath, Form(new Dictionary<string, string>
        {
            ["Token"] = TokenFromPath(invitePath),
            ["Input.Password"] = password,
            ["Input.ConfirmPassword"] = password,
            ["__RequestVerificationToken"] = ExtractAntiforgeryToken(html),
        }));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("حساب شما فعال شد", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    private static Guid FindUserId(string html, string email)
    {
        var match = Regex.Match(
            html,
            $"data-user-id=\"([0-9a-fA-F-]{{36}})\" data-user-email=\"{Regex.Escape(email)}\"",
            RegexOptions.CultureInvariant);

        Assert.True(match.Success, $"User row for {email} was not rendered.");
        return Guid.Parse(match.Groups[1].Value);
    }

    private static string TokenFromPath(string path)
    {
        var marker = path.IndexOf("token=", StringComparison.Ordinal);
        Assert.True(marker >= 0, "Invite path did not contain a token.");
        return path[(marker + "token=".Length)..];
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
        var token = ExtractAntiforgeryToken(html);

        var response = await client.PostAsync(
            "/admin/login",
            Form(new Dictionary<string, string>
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
            response = await client.PostAsync(
                "/admin/login/otp",
                Form(new Dictionary<string, string>
                {
                    ["Input.Code"] = otp.LastCode ?? string.Empty,
                    ["__RequestVerificationToken"] = ExtractAntiforgeryToken(body),
                }));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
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

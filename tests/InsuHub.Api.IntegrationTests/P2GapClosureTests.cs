using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using InsuHub.Application.Identity;
using InsuHub.Application.Inquiries;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace InsuHub.Api.IntegrationTests;

public sealed class P2GapClosureTests
{
    [Fact]
    public async Task GuestInquiryLinksToCustomerAfterOtpLogin()
    {
        var inquiryId = Guid.NewGuid();
        var factory = new InsuHubWebApplicationFactory();
        using var scope = factory.Services.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<IInquiryStore>();
        var input = InsuHub.Domain.Inquiries.InquiryInput.Create(
            "12ب34567",
            "0012345678",
            "1990-01-01",
            "09121234567",
            "1311111111");
        await store.AddAsync(new InsuHub.Domain.Inquiries.Inquiry(inquiryId, "demo-broker", Guid.Empty, input, DateTimeOffset.UtcNow));
        factory.Dispose();

        var sms = new CapturingSmsSender();
        using var baseFactory = new InsuHubWebApplicationFactory();
        using var appFactory = baseFactory.WithWebHostBuilder(b =>
            b.ConfigureServices(services =>
            {
                services.RemoveAll<ISmsSender>();
                services.AddSingleton<ISmsSender>(sms);
                services.AddSingleton<IInquiryStore>(store);
            }));
        using var client = appFactory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });

        var request = await client.PostAsJsonAsync("/api/v1/auth/otp/request", new
        {
            tenantCode = "demo-broker",
            phoneNumber = "09121234567",
        });
        Assert.Equal(HttpStatusCode.OK, request.StatusCode);

        var verify = await client.PostAsJsonAsync("/api/v1/auth/otp/verify", new
        {
            tenantCode = "demo-broker",
            phoneNumber = "09121234567",
            code = sms.LastCode,
        });
        Assert.Equal(HttpStatusCode.OK, verify.StatusCode);
        var payload = await verify.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.NotNull(payload?.Data?.AccessToken);
        var customerId = payload!.Data!.User!.Id;

        using var meRequest = new HttpRequestMessage(HttpMethod.Get, "/api/v1/inquiries");
        meRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", payload.Data.AccessToken);
        var list = await client.SendAsync(meRequest);
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);

        var linked = await store.FindAsync("demo-broker", inquiryId);
        Assert.NotNull(linked);
        Assert.Equal(customerId, linked!.CustomerId);
    }

    [Fact]
    public async Task NotificationTemplatePreviewAndVersioningWorks()
    {
        using var factory = new InsuHubWebApplicationFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = true,
            HandleCookies = true,
        });
        await LoginStaffAsync(client, factory.StaffOtp, "admin@insuhub.local", "Admin!23456");

        var first = await client.PostAsJsonAsync("/api/v1/admin/notification-templates", new
        {
            key = "inquiry_completed",
            channel = "sms",
            subject = "",
            body = "سلام {{name}}، استعلام شما تکمیل شد.",
            active = true,
        });
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        var firstBody = await first.Content.ReadAsStringAsync();
        Assert.Contains("\"version\":1", firstBody, StringComparison.Ordinal);

        var second = await client.PostAsJsonAsync("/api/v1/admin/notification-templates", new
        {
            key = "inquiry_completed",
            channel = "sms",
            subject = "",
            body = "سلام {{name}}، استعلام شما با کد {{code}} تکمیل شد.",
            active = true,
        });
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        var secondBody = await second.Content.ReadAsStringAsync();
        Assert.Contains("\"version\":2", secondBody, StringComparison.Ordinal);

        var preview = await client.PostAsJsonAsync(
            "/api/v1/admin/notification-templates/inquiry_completed/sms/preview",
            new { variables = new Dictionary<string, string> { ["name"] = "علی" } });
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        var previewBody = await preview.Content.ReadAsStringAsync();
        Assert.Contains("سلام علی", previewBody, StringComparison.Ordinal);
        Assert.Contains("code", previewBody, StringComparison.Ordinal);
    }

    private static async Task LoginStaffAsync(HttpClient client, CapturingStaffDeviceOtpService otp, string email, string password)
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
            await client.PostAsync(
                "/admin/login/otp",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["Input.Code"] = otp.LastCode ?? string.Empty,
                    ["__RequestVerificationToken"] = otpToken,
                }));
        }
    }

    private static string ExtractAntiforgeryToken(string html)
    {
        var match = System.Text.RegularExpressions.Regex.Match(
            html,
            "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"",
            System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        Assert.True(match.Success, "Antiforgery token was not rendered.");
        return match.Groups[1].Value;
    }

    private sealed class CapturingSmsSender : ISmsSender
    {
        public string? LastCode { get; private set; }

        public Task SendOtpAsync(string phoneNumber, string code, CancellationToken cancellationToken = default)
        {
            LastCode = code;
            return Task.CompletedTask;
        }
    }

    private sealed record AuthResponse(AuthData? Data);
    private sealed record AuthData(string? AccessToken, DateTimeOffset AccessTokenExpiresAt, AuthUser? User);
    private sealed record AuthUser(Guid Id, string? TenantCode, string? PhoneNumber);
}

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using InsuHub.Application.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace InsuHub.Api.IntegrationTests;

public sealed class CustomerOtpAuthTests
{
    [Fact]
    public async Task RequestVerifyRefreshMeAndLogoutWorks()
    {
        var sms = new CapturingSmsSender();
        using var baseFactory = new InsuHubWebApplicationFactory();
        using var factory = baseFactory.WithWebHostBuilder(b =>
            b.ConfigureServices(services =>
            {
                services.RemoveAll<ISmsSender>();
                services.AddSingleton<ISmsSender>(sms);
            }));
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });

        var request = await client.PostAsJsonAsync("/api/v1/auth/otp/request", new
        {
            tenantCode = "demo-broker",
            phoneNumber = "09121234567",
        });
        Assert.Equal(HttpStatusCode.OK, request.StatusCode);
        Assert.NotNull(sms.LastCode);
        Assert.Equal("09121234567", sms.LastPhone);

        var verify = await client.PostAsJsonAsync("/api/v1/auth/otp/verify", new
        {
            tenantCode = "demo-broker",
            phoneNumber = "09121234567",
            code = sms.LastCode,
        });
        Assert.Equal(HttpStatusCode.OK, verify.StatusCode);
        var verifyPayload = await verify.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.NotNull(verifyPayload?.Data?.AccessToken);
        Assert.Equal("demo-broker", verifyPayload?.Data?.User?.TenantCode);
        Assert.Contains(GetSetCookieHeaders(verify), h => h.Contains("insuhub.customer.refresh", StringComparison.Ordinal));

        using var meRequest = new HttpRequestMessage(HttpMethod.Get, "/api/v1/auth/me");
        meRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", verifyPayload!.Data!.AccessToken);
        var me = await client.SendAsync(meRequest);
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        var mePayload = await me.Content.ReadFromJsonAsync<MeResponse>();
        Assert.Equal("09121234567", mePayload?.Data?.PhoneNumber);
        Assert.Equal("customer", mePayload?.Data?.Role);

        var refresh = await client.PostAsync("/api/v1/auth/refresh", null);
        Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
        var refreshPayload = await refresh.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.NotNull(refreshPayload?.Data?.AccessToken);

        var logout = await client.PostAsync("/api/v1/auth/logout", null);
        Assert.Equal(HttpStatusCode.OK, logout.StatusCode);

        var refreshAfterLogout = await client.PostAsync("/api/v1/auth/refresh", null);
        Assert.Equal(HttpStatusCode.Unauthorized, refreshAfterLogout.StatusCode);
    }

    [Fact]
    public async Task VerifyRejectsInvalidCodeAndUnknownTenant()
    {
        var sms = new CapturingSmsSender();
        using var baseFactory = new InsuHubWebApplicationFactory();
        using var factory = baseFactory.WithWebHostBuilder(b =>
            b.ConfigureServices(services =>
            {
                services.RemoveAll<ISmsSender>();
                services.AddSingleton<ISmsSender>(sms);
            }));
        using var client = factory.CreateClient();

        var badTenant = await client.PostAsJsonAsync("/api/v1/auth/otp/request", new
        {
            tenantCode = "missing",
            phoneNumber = "09121234567",
        });
        Assert.Equal(HttpStatusCode.BadRequest, badTenant.StatusCode);

        await client.PostAsJsonAsync("/api/v1/auth/otp/request", new
        {
            tenantCode = "demo-broker",
            phoneNumber = "09121234567",
        });

        var badCode = await client.PostAsJsonAsync("/api/v1/auth/otp/verify", new
        {
            tenantCode = "demo-broker",
            phoneNumber = "09121234567",
            code = "00000",
        });
        Assert.Equal(HttpStatusCode.BadRequest, badCode.StatusCode);
    }

    private static IEnumerable<string> GetSetCookieHeaders(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out var values) ? values : [];

    private sealed class CapturingSmsSender : ISmsSender
    {
        public string? LastPhone { get; private set; }
        public string? LastCode { get; private set; }

        public Task SendOtpAsync(string phoneNumber, string code, CancellationToken cancellationToken = default)
        {
            LastPhone = phoneNumber;
            LastCode = code;
            return Task.CompletedTask;
        }
    }

    private sealed record AuthResponse(AuthData? Data);
    private sealed record AuthData(string? AccessToken, DateTimeOffset AccessTokenExpiresAt, AuthUser? User);
    private sealed record AuthUser(Guid Id, string? TenantCode, string? PhoneNumber);
    private sealed record MeResponse(MeData? Data);
    private sealed record MeData(string? Id, string? TenantCode, string? PhoneNumber, string? Role);
}

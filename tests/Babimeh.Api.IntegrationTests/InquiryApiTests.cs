using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Babimeh.Application.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Babimeh.Api.IntegrationTests;

public sealed class InquiryApiTests
{
    private const string Tenant = "demo-broker";

    [Fact]
    public async Task AnonymousCannotCreateInquiry()
    {
        using var host = new FactoryHandle();
        using var client = host.Factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/v1/inquiries", ValidPayload());

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task InquiryRunsAllServicesInParallelAndApproves()
    {
        var sms = new CapturingSmsSender();
        using var host = new FactoryHandle(sms);
        using var client = host.Factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        var token = await SignInAsync(client, sms, "09120001111");

        var started = await PostInquiryAsync(client, token, ValidPayload());
        Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);

        // pending/running (FR-CUST-003).
        var initial = await ReadAsync(started);
        Assert.Equal("running", initial!.Data!.Status);
        Assert.Equal(3, initial.Data.Services!.Length);
        Assert.Null(initial.Data.Decision);

        var completed = await WaitForCompletionAsync(client, token, initial.Data.Id);
        Assert.Equal("completed", completed.Data!.Status);
        Assert.NotNull(completed.Data.Decision);
        Assert.Equal("approved", completed.Data.Decision!.Outcome);
        Assert.True(completed.Data.Decision.CanContinueToQuotes);
        Assert.All(completed.Data.Services!, s => Assert.Equal("success", s.State));
    }

    [Fact]
    public async Task InvalidNationalIdIsRejectedByDecisionEngine()
    {
        var sms = new CapturingSmsSender();
        using var host = new FactoryHandle(sms);
        using var client = host.Factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        var token = await SignInAsync(client, sms, "09120003333");

        var started = await PostInquiryAsync(client, token, new
        {
            plate = "12b345-67",
            ownerNationalId = "0012345678",
            birthDate = "1990-05-12",
            mobile = "09120003333",
            postalCode = "1234567890",
        });

        Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);
        var payload = await ReadAsync(started);
        var completed = await WaitForCompletionAsync(client, token, payload!.Data!.Id);

        Assert.Equal("rejected", completed.Data!.Decision!.Outcome);
        Assert.Contains(completed.Data.Decision.Reasons!, r => r.Code == "IDENTITY_FAILED");
    }

    [Fact]
    public async Task InvalidFormIsRejectedWithValidationDetails()
    {
        var sms = new CapturingSmsSender();
        using var host = new FactoryHandle(sms);
        using var client = host.Factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        var token = await SignInAsync(client, sms, "09120004444");

        var response = await PostInquiryAsync(client, token, new
        {
            plate = "12",
            ownerNationalId = "123",
            birthDate = "not-a-date",
            mobile = "12345",
            postalCode = "99",
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("INQUIRY_INVALID_INPUT", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OtherCustomerCannotReadInquiry()
    {
        var sms = new CapturingSmsSender();
        using var host = new FactoryHandle(sms);
        using var owner = host.Factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        using var stranger = host.Factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });

        var ownerToken = await SignInAsync(owner, sms, "09120005555");
        var strangerToken = await SignInAsync(stranger, sms, "09120006666");

        var started = await PostInquiryAsync(owner, ownerToken, ValidPayload());
        var payload = await ReadAsync(started);

        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/inquiries/{payload!.Data!.Id}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", strangerToken);
        var response = await stranger.SendAsync(request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task CustomerListsOnlyOwnInquiries()
    {
        var sms = new CapturingSmsSender();
        using var host = new FactoryHandle(sms);
        using var client = host.Factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        var token = await SignInAsync(client, sms, "09120007777");

        await PostInquiryAsync(client, token, ValidPayload());
        var other = await PostInquiryAsync(client, token, ValidPayload() with { Plate = "45ج678-90" });

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/inquiries");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("45ج67890", body, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Accepted, other.StatusCode);
    }

    private static Payload ValidPayload() => new("12ب345-67", "0012345679", "1990-05-12", "09120001111", "1234567890");

    private sealed record Payload(string Plate, string OwnerNationalId, string BirthDate, string Mobile, string PostalCode);

    /// <summary>
    /// WithWebHostBuilder factory
    /// holder.
    /// </summary>
    private sealed class FactoryHandle : IDisposable
    {
        private readonly WebApplicationFactory<Program> _base;

        public FactoryHandle(CapturingSmsSender? sms = null)
        {
            var baseFactory = new BabimehWebApplicationFactory();
            _base = baseFactory;
            Factory = sms is null
                ? baseFactory
                : baseFactory.WithWebHostBuilder(b => b.ConfigureServices(services =>
                {
                    services.RemoveAll<ISmsSender>();
                    services.AddSingleton<ISmsSender>(sms);
                }));
        }

        public WebApplicationFactory<Program> Factory { get; }

        public void Dispose()
        {
            Factory.Dispose();
            _base.Dispose();
        }
    }

    private static async Task<string> SignInAsync(HttpClient client, CapturingSmsSender sms, string phone)
    {
        var request = await client.PostAsJsonAsync("/api/v1/auth/otp/request", new { tenantCode = Tenant, phoneNumber = phone });
        Assert.Equal(HttpStatusCode.OK, request.StatusCode);

        var verify = await client.PostAsJsonAsync("/api/v1/auth/otp/verify", new { tenantCode = Tenant, phoneNumber = phone, code = sms.LastCode });
        Assert.Equal(HttpStatusCode.OK, verify.StatusCode);

        var payload = await verify.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.NotNull(payload?.Data?.AccessToken);
        return payload!.Data!.AccessToken;
    }

    private static async Task<HttpResponseMessage> PostInquiryAsync(HttpClient client, string token, object payload)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/inquiries") { Content = JsonContent.Create(payload) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await client.SendAsync(request);
    }

    private static async Task<InquiryResponse?> ReadAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<InquiryResponse>();

    private static async Task<InquiryResponse> WaitForCompletionAsync(HttpClient client, string token, Guid id)
    {
        for (var attempt = 0; attempt < 60; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/inquiries/{id}");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            var response = await client.SendAsync(request);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

            var payload = await ReadAsync(response);
            if (payload?.Data?.Status == "completed")
            {
                return payload;
            }

            await Task.Delay(150);
        }

        throw new TimeoutException("Inquiry did not complete in time.");
    }

    private sealed record InquiryResponse(InquiryData? Data);

    private sealed record InquiryData(
        Guid Id,
        string? Status,
        InquiryServiceData[]? Services,
        InquiryDecisionData? Decision);

    private sealed record InquiryServiceData(string? Kind, string? State, string? Error);

    private sealed record InquiryDecisionData(
        string? Outcome,
        bool CanContinueToQuotes,
        int NoClaimDiscountPercent,
        InquiryReasonData[]? Reasons);

    private sealed record InquiryReasonData(string? Code, string? Message);

    private sealed record AuthResponse(AuthData? Data);

    private sealed record AuthData(string? AccessToken);

    private sealed class CapturingSmsSender : ISmsSender
    {
        public string? LastCode { get; private set; }

        public Task SendOtpAsync(string phoneNumber, string code, CancellationToken cancellationToken = default)
        {
            LastCode = code;
            return Task.CompletedTask;
        }
    }
}

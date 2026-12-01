using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Babimeh.Application.Identity;
using Babimeh.Infrastructure.Auditing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Babimeh.Api.IntegrationTests;

public sealed class DiscountTransferApiTests
{
    private const string Tenant = "demo-broker";

    [Fact]
    public async Task AnonymousCannotRunPrecheck()
    {
        using var host = new DiscountTransferHost();

        var response = await host.Client.PostAsJsonAsync(
            "/api/v1/discount-transfers/precheck",
            EligiblePayload());

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task EligiblePrecheckReturnsRuleSetChecksWithoutCreatingRequest()
    {
        using var host = new DiscountTransferHost();
        var token = await host.SignInAsync("09124440001");

        var response = await host.PostAsync(token, "/api/v1/discount-transfers/precheck", EligiblePayload());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var data = await ReadDataAsync(response);
        Assert.True(data.GetProperty("eligible").GetBoolean());
        Assert.Equal(45, data.GetProperty("discountPercent").GetInt32());
        Assert.Equal(3, data.GetProperty("ruleSet").GetProperty("version").GetInt32());
        Assert.Equal(4, data.GetProperty("requiredDocuments").GetArrayLength());
        Assert.All(
            data.GetProperty("checks").EnumerateArray(),
            check => Assert.True(check.GetProperty("passed").GetBoolean()));

        // precheck.
        var audit = host.Factory.Services.GetRequiredService<InMemoryAuditStore>().Snapshot();
        Assert.DoesNotContain(audit, entry => entry.Action == "discount_transfer.created");
    }

    [Fact]
    public async Task IneligiblePrecheckExplainsRejectedRuleWithMessage()
    {
        using var host = new DiscountTransferHost();
        var token = await host.SignInAsync("09124440002");

        var response = await host.PostAsync(
            token,
            "/api/v1/discount-transfers/precheck",
            EligiblePayload(targetVehicleYear: 1385));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var data = await ReadDataAsync(response);
        Assert.False(data.GetProperty("eligible").GetBoolean());
        Assert.Equal("MIN_VEHICLE_YEAR", data.GetProperty("rejectionReasonCode").GetString());

        var failed = data.GetProperty("checks")
            .EnumerateArray()
            .First(check => check.GetProperty("rule").GetString() == "min_vehicle_year");
        Assert.Equal("min_vehicle_year", failed.GetProperty("rule").GetString());
        Assert.Contains("۱۳۸۵", failed.GetProperty("message").GetString());
    }

    [Fact]
    public async Task MissingTransferorDiscountIsReportedAsNotEligible()
    {
        using var host = new DiscountTransferHost();
        var token = await host.SignInAsync("09124440003");

        var response = await host.PostAsync(
            token,
            "/api/v1/discount-transfers/precheck",
            EligiblePayload(transferorNationalId: "0087654320"));

        var data = await ReadDataAsync(response);
        Assert.False(data.GetProperty("eligible").GetBoolean());
        Assert.Equal("TRANSFEROR_DISCOUNT", data.GetProperty("rejectionReasonCode").GetString());
        Assert.Contains("سنهاب", FirstFailedMessage(data));
    }

    [Fact]
    public async Task CreatingRequestRequiresLegalAcceptance()
    {
        using var host = new DiscountTransferHost();
        var token = await host.SignInAsync("09124440004");

        var response = await host.PostAsync(
            token,
            "/api/v1/discount-transfers",
            EligiblePayload(legalAccepted: false));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("LEGAL_ACCEPTANCE_REQUIRED", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task CreatingEligibleRequestStartsPendingDocumentsAndRecordsAudit()
    {
        using var host = new DiscountTransferHost();
        var token = await host.SignInAsync("09124440005");

        var response = await host.PostAsync(token, "/api/v1/discount-transfers", EligiblePayload());

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var data = await ReadDataAsync(response);
        Assert.Equal("pendingdocuments", data.GetProperty("status").GetString());
        Assert.Equal(45, data.GetProperty("discountPercent").GetInt32());
        Assert.Equal("parent", data.GetProperty("relationship").GetString());
        Assert.True(data.GetProperty("relationshipVerified").GetBoolean());
        Assert.Equal("*******679", data.GetProperty("receiverNationalIdMasked").GetString());

        var createdAt = data.GetProperty("createdAt").GetDateTimeOffset();
        var expiresAt = data.GetProperty("expiresAt").GetDateTimeOffset();
        Assert.Equal(TimeSpan.FromDays(7), expiresAt - createdAt);

        var audit = host.Factory.Services.GetRequiredService<InMemoryAuditStore>().Snapshot();
        var entry = audit.Single(item => item.Action == "discount_transfer.created");
        Assert.Equal(Tenant, entry.TenantCode);
        Assert.Contains("45", entry.Summary);
        Assert.Equal(data.GetProperty("id").GetGuid().ToString(), entry.EntityId);
    }

    [Fact]
    public async Task SecondActiveRequestForSameTransferorIsRejected()
    {
        using var host = new DiscountTransferHost();
        var token = await host.SignInAsync("09124440006");

        var first = await host.PostAsync(token, "/api/v1/discount-transfers", EligiblePayload());
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);

        var second = await host.PostAsync(token, "/api/v1/discount-transfers", EligiblePayload());

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Contains("ACTIVE_TRANSFER_EXISTS", await second.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task IneligibleRequestIsNotPersisted()
    {
        using var host = new DiscountTransferHost();
        var token = await host.SignInAsync("09124440007");

        var response = await host.PostAsync(
            token,
            "/api/v1/discount-transfers",
            EligiblePayload(targetVehicleValue: 12_000_000_000L));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("MAX_VEHICLE_VALUE", body);
        Assert.Contains("سقف مجاز", body);
    }

    [Fact]
    public async Task UnverifiedRelationshipBlocksCreation()
    {
        using var host = new DiscountTransferHost();
        var token = await host.SignInAsync("09124440008");

        var response = await host.PostAsync(
            token,
            "/api/v1/discount-transfers",
            EligiblePayload(receiverNationalId: "0012345677"));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Contains("RELATIONSHIP_VERIFIED", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task RequestIsVisibleOnlyToOwner()
    {
        using var host = new DiscountTransferHost();
        var ownerToken = await host.SignInAsync("09124440009");
        var strangerToken = await host.SignInAsync("09124440010");

        var created = await host.PostAsync(ownerToken, "/api/v1/discount-transfers", EligiblePayload());
        var id = (await ReadDataAsync(created)).GetProperty("id").GetGuid();

        var owner = await host.GetAsync(ownerToken, $"/api/v1/discount-transfers/{id}");
        Assert.Equal(HttpStatusCode.OK, owner.StatusCode);

        var stranger = await host.GetAsync(strangerToken, $"/api/v1/discount-transfers/{id}");
        Assert.Equal(HttpStatusCode.NotFound, stranger.StatusCode);
    }

    [Fact]
    public async Task UnknownCompanyIsRejected()
    {
        using var host = new DiscountTransferHost();
        var token = await host.SignInAsync("09124440011");

        var response = await host.PostAsync(
            token,
            "/api/v1/discount-transfers/precheck",
            EligiblePayload(companyCode: "unknown"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("COMPANY_NOT_FOUND", await response.Content.ReadAsStringAsync());
    }

    private static string FirstFailedMessage(JsonElement data) =>
        data.GetProperty("checks")
            .EnumerateArray()
            .First(check => !check.GetProperty("passed").GetBoolean())
            .GetProperty("message")
            .GetString()!;

    private static object EligiblePayload(
        string transferorNationalId = "0087654321",
        string receiverNationalId = "0012345679",
        string companyCode = "alborz",
        int targetVehicleYear = 1395,
        long targetVehicleValue = 8_500_000_000L,
        bool legalAccepted = true) => new
        {
            companyCode,
            transferorNationalId,
            receiverNationalId,
            relationship = "parent",
            sourcePlate = "45ج678-90",
            targetPlate = "12ب345-67",
            targetVehicleCategory = "sedan",
            targetVehicleYear,
            targetVehicleValue,
            targetClaimCount = 0,
            legalAccepted,
        };

    private static async Task<JsonElement> ReadDataAsync(HttpResponseMessage response)
    {
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("data").Clone();
    }

    private sealed class DiscountTransferHost : IDisposable
    {
        private readonly CapturingSms _sms = new();
        private readonly WebApplicationFactory<Program> _base;
        private readonly HttpClient _client;

        public DiscountTransferHost()
        {
            var baseFactory = new BabimehWebApplicationFactory();
            _base = baseFactory;
            Factory = baseFactory.WithWebHostBuilder(builder =>
            {
                builder.ConfigureServices(services =>
                {
                    services.RemoveAll<ISmsSender>();
                    services.AddSingleton<ISmsSender>(_sms);
                });
            });

            _client = Factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        }

        public WebApplicationFactory<Program> Factory { get; }

        public HttpClient Client => _client;

        public async Task<string> SignInAsync(string phone)
        {
            await Client.PostAsJsonAsync(
                "/api/v1/auth/otp/request",
                new { tenantCode = Tenant, phoneNumber = phone });
            var verify = await Client.PostAsJsonAsync(
                "/api/v1/auth/otp/verify",
                new { tenantCode = Tenant, phoneNumber = phone, code = _sms.LastCode });
            verify.EnsureSuccessStatusCode();
            var payload = await verify.Content.ReadFromJsonAsync<AuthResponse>();
            return payload?.Data?.AccessToken
                ?? throw new InvalidOperationException("OTP verify did not return an access token.");
        }

        public Task<HttpResponseMessage> PostAsync(string token, string path, object payload)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(payload) };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return Client.SendAsync(request);
        }

        public Task<HttpResponseMessage> GetAsync(string token, string path)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, path);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return Client.SendAsync(request);
        }

        public void Dispose()
        {
            _client.Dispose();
            Factory.Dispose();
            _base.Dispose();
        }
    }

    private sealed class CapturingSms : ISmsSender
    {
        public string? LastCode { get; private set; }

        public Task SendOtpAsync(string phoneNumber, string code, CancellationToken cancellationToken = default)
        {
            LastCode = code;
            return Task.CompletedTask;
        }
    }

    private sealed record AuthResponse(AuthData? Data);
    private sealed record AuthData(string? AccessToken);
}

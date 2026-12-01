using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Babimeh.Application.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Babimeh.Api.IntegrationTests;

public sealed class QuoteApiTests
{
    private const string Tenant = "demo-broker";

    [Fact]
    public async Task AnonymousCannotRequestQuotes()
    {
        using var host = new QuoteHost();
        var inquiryId = Guid.NewGuid();

        var response = await host.Client.PostAsync($"/api/v1/inquiries/{inquiryId}/quotes", null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ApprovedInquiryReturnsSortedQuotesWithExcludedCompany()
    {
        using var host = new QuoteHost();
        var token = await host.SignInAsync("09123330001");
        var inquiryId = await host.ApprovedInquiryAsync(token);

        var response = await host.PostQuoteRequestAsync(token, inquiryId);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var payload = await response.Content.ReadFromJsonAsync<QuoteSetResponse>();
        var data = payload!.Data!;
        var quotes = data.Quotes!;

        Assert.Equal(3, quotes.Length);
        Assert.Equal(quotes.Select(q => q.TotalAmount).OrderBy(x => x), quotes.Select(q => q.TotalAmount));

        // (FR-QUOTE-002).
        Assert.All(quotes, q =>
            Assert.Equal(
                q.TotalAmount,
                q.Breakdown!.PremiumBase - q.Breakdown.DiscountAmount + q.Breakdown.PenaltyAmount
                    + q.Breakdown.ExtrasAmount + q.Breakdown.LeviesAmount + q.Breakdown.RoundingAdjustment));

        // (FR-QUOTE-006).
        Assert.Contains(data.Excluded!, e => e.CompanyCode == "sina" && e.ReasonCode == "COMPANY_NO_RATE");

        Assert.Equal("baseline-1404", data.RuleSet!.Code);
        Assert.Equal(1, data.RuleSet.Version);
        Assert.Equal(1404, data.Product!.TariffYear);
        Assert.False(data.Expired);
        Assert.Equal(TimeSpan.FromMinutes(15), data.ExpiresAt - data.GeneratedAt);
        Assert.All(quotes, q => Assert.True(q.Payable));
    }

    [Fact]
    public async Task QuotesAreReadableByOwnerAndHiddenFromOthers()
    {
        using var host = new QuoteHost();
        var ownerToken = await host.SignInAsync("09123330002");
        var strangerToken = await host.SignInAsync("09123330003");
        var inquiryId = await host.ApprovedInquiryAsync(ownerToken);
        (await host.PostQuoteRequestAsync(ownerToken, inquiryId)).EnsureSuccessStatusCode();

        var owner = await host.GetAsync(ownerToken, $"/api/v1/inquiries/{inquiryId}/quotes");
        Assert.Equal(HttpStatusCode.OK, owner.StatusCode);

        var stranger = await host.GetAsync(strangerToken, $"/api/v1/inquiries/{inquiryId}/quotes");
        Assert.Equal(HttpStatusCode.NotFound, stranger.StatusCode);
    }

    [Fact]
    public async Task RejectedInquiryIsNotEligibleForQuotes()
    {
        using var host = new QuoteHost();
        var token = await host.SignInAsync("09123330004");
        var inquiryId = await host.StartAndWaitAsync(token, new
        {
            plate = "12ب345-67",
            ownerNationalId = "0012345678",
            birthDate = "1990-05-12",
            mobile = "09123330004",
            postalCode = "1234567890",
        });

        var response = await host.PostQuoteRequestAsync(token, inquiryId);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("QUOTE_NOT_ELIGIBLE", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExpiredQuotesAreNotPayable()
    {
        using var host = new QuoteHost(new Dictionary<string, string?>
        {
            ["Pricing:QuoteLifetimeSeconds"] = "1",
        });
        var token = await host.SignInAsync("09123330005");
        var inquiryId = await host.ApprovedInquiryAsync(token);
        (await host.PostQuoteRequestAsync(token, inquiryId)).EnsureSuccessStatusCode();

        await Task.Delay(1200);

        var response = await host.GetAsync(token, $"/api/v1/inquiries/{inquiryId}/quotes");
        var data = (await response.Content.ReadFromJsonAsync<QuoteSetResponse>())!.Data!;

        Assert.True(data.Expired);
        Assert.All(data.Quotes!, q =>
        {
            Assert.False(q.Payable);
            Assert.Equal("expired", q.Status);
        });
    }

    private sealed class QuoteHost : IDisposable
    {
        private readonly CapturingSms _sms = new();
        private readonly WebApplicationFactory<Program> _base;
        private readonly HttpClient _client;

        public QuoteHost(Dictionary<string, string?>? config = null)
        {
            var baseFactory = new BabimehWebApplicationFactory();
            _base = baseFactory;
            Factory = baseFactory.WithWebHostBuilder(builder =>
            {
                if (config is not null)
                {
                    builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(config));
                }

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
            await Client.PostAsJsonAsync("/api/v1/auth/otp/request", new { tenantCode = Tenant, phoneNumber = phone });
            var verify = await Client.PostAsJsonAsync("/api/v1/auth/otp/verify",
                new { tenantCode = Tenant, phoneNumber = phone, code = _sms.LastCode });
            verify.EnsureSuccessStatusCode();
            var payload = await verify.Content.ReadFromJsonAsync<AuthResponse>();
            return payload?.Data?.AccessToken
                ?? throw new InvalidOperationException("OTP verify did not return an access token.");
        }

        public async Task<Guid> ApprovedInquiryAsync(string token) => await StartAndWaitAsync(token, new
        {
            plate = "12ب345-67",
            ownerNationalId = "0012345679",
            birthDate = "1990-05-12",
            mobile = "09123330001",
            postalCode = "1234567890",
        });

        public async Task<Guid> StartAndWaitAsync(string token, object payload)
        {
            using var create = new HttpRequestMessage(HttpMethod.Post, "/api/v1/inquiries") { Content = JsonContent.Create(payload) };
            create.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            var created = await Client.SendAsync(create);
            Assert.Equal(HttpStatusCode.Accepted, created.StatusCode);
            var started = await created.Content.ReadFromJsonAsync<InquiryResponse>();
            var id = started!.Data!.Id;

            for (var attempt = 0; attempt < 100; attempt++)
            {
                var response = await GetAsync(token, $"/api/v1/inquiries/{id}");
                var current = await response.Content.ReadFromJsonAsync<InquiryResponse>();
                if (current?.Data?.Status == "completed")
                {
                    return id;
                }

                await Task.Delay(100);
            }

            throw new TimeoutException("Inquiry did not complete in time.");
        }

        public Task<HttpResponseMessage> PostQuoteRequestAsync(string token, Guid inquiryId)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/inquiries/{inquiryId}/quotes");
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
    private sealed record InquiryResponse(InquiryData? Data);
    private sealed record InquiryData(Guid Id, string? Status);
    private sealed record QuoteSetResponse(QuoteSetData? Data);

    private sealed record QuoteSetData(
        Guid InquiryId,
        RuleSetData? RuleSet,
        ProductData? Product,
        decimal DiscountPercent,
        DateTimeOffset GeneratedAt,
        DateTimeOffset ExpiresAt,
        bool Expired,
        QuoteData[]? Quotes,
        ExcludedData[]? Excluded);

    private sealed record RuleSetData(string? Code, int Version);
    private sealed record ProductData(int TariffYear, string? VehicleGroup, string? CoverageLimit);
    private sealed record QuoteData(
        Guid Id,
        string? CompanyCode,
        string? CompanyName,
        decimal DiscountPercent,
        BreakdownData? Breakdown,
        long TotalAmount,
        string? Status,
        DateTimeOffset ValidUntil,
        bool Payable);

    private sealed record BreakdownData(
        long PremiumBase,
        long DiscountAmount,
        long PenaltyAmount,
        long ExtrasAmount,
        long LeviesAmount,
        long RoundingAdjustment,
        long TotalAmount);

    private sealed record ExcludedData(string? CompanyCode, string? CompanyName, string? ReasonCode, string? Reason);
}

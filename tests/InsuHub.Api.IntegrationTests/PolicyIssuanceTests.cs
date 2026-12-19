using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using InsuHub.Application.Identity;
using InsuHub.Application.Policies;
using InsuHub.Application.Pricing;
using InsuHub.Domain.Inquiries;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace InsuHub.Api.IntegrationTests;

public sealed class PolicyIssuanceTests
{
    private const string Tenant = "demo-broker";
    private static readonly string[] InsurerCodes = ["asia", "iran", "alborz", "sina"];

    [Fact]
    public async Task VerifiedPaymentIssuesPolicyAutomatically()
    {
        using var host = new PolicyHost();
        var token = await host.SignInAsync("09125550001");
        var (orderId, payment) = await host.PaidOrderAsync(token);

        var detail = await host.GetAsync(token, $"/api/v1/me/orders/{orderId}");
        var order = (await detail.Content.ReadFromJsonAsync<OrderDetailResponse>())!.Data!;

        Assert.Equal("issued", order.Status);
        Assert.NotNull(order.Policy);
        Assert.StartsWith("POL-", order.Policy!.PolicyNumber, StringComparison.Ordinal);
        Assert.False(string.IsNullOrWhiteSpace(order.Policy.TrackingCode));
        Assert.Equal("auto", order.Policy.IssueMode);
        Assert.Contains("token=", order.Policy.DocumentUrl, StringComparison.Ordinal);
        Assert.Contains(order.Events!, e => e.Type == "policy.issued");

        //.
        Assert.Equal(order.Policy.StartsAt.AddYears(1), order.Policy.EndsAt);

        // (FR-POL-004).
        var notification = Assert.Single(host.Notifications.Sent);
        Assert.Equal(order.Policy.PolicyNumber, notification.PolicyNumber);
        Assert.Contains("token=", notification.DocumentUrl, StringComparison.Ordinal);

        Assert.Equal(payment.OrderId, orderId);
    }

    [Fact]
    public async Task InactiveCatalogCompanyIsExcludedFromQuotes()
    {
        using var host = new PolicyHost();
        var token = await host.SignInAsync("09125550009");

        await using (var scope = host.Factory.Services.CreateAsyncScope())
        {
            var catalog = scope.ServiceProvider.GetRequiredService<IPlatformCatalogService>();
            var disabled = await catalog.UpdateCompanyAsync(
                new CatalogActor(Guid.NewGuid(), "admin@insuhub.local"),
                "iran",
                "بیمه ایران",
                "third_party",
                logoUrl: null,
                active: false);
            Assert.True(disabled.Succeeded, disabled.ErrorMessage);
        }

        var inquiryId = await host.StartAndWaitAsync(token);
        var response = await host.PostAsync(token, $"/api/v1/inquiries/{inquiryId}/quotes", null);
        response.EnsureSuccessStatusCode();
        var payload = (await response.Content.ReadFromJsonAsync<QuoteSetResponse>())!.Data!;

        Assert.DoesNotContain(payload.Quotes!, quote => quote.CompanyCode == "iran");
        Assert.Contains(payload.Excluded!, excluded =>
            excluded.CompanyCode == "iran" && excluded.ReasonCode == "COMPANY_INACTIVE");
    }

    [Fact]
    public async Task PolicyDocumentIsDownloadableWithOwnerTokenOnly()
    {
        using var host = new PolicyHost();
        var token = await host.SignInAsync("09125550002");
        var (orderId, _) = await host.PaidOrderAsync(token);
        var order = (await (await host.GetAsync(token, $"/api/v1/me/orders/{orderId}"))
            .Content.ReadFromJsonAsync<OrderDetailResponse>())!.Data!;

        var policy = order.Policy!;
        var download = await host.Client.GetAsync(policy.DocumentUrl);
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal("application/pdf", download.Content.Headers.ContentType?.MediaType);
        Assert.Equal($"policy-{policy.PolicyNumber}.pdf", download.Content.Headers.ContentDisposition?.FileName?.Trim('"'));

        // FR-POL-002: PDF.
        var pdf = await download.Content.ReadAsByteArrayAsync();
        Assert.True(pdf.Length > 2000, $"unexpected pdf size {pdf.Length}");
        Assert.Equal("%PDF"u8.ToArray(), pdf[..4]);
        var latin = System.Text.Encoding.Latin1.GetString(pdf);
        Assert.True(
            latin.Contains("dana", StringComparison.OrdinalIgnoreCase) ||
            latin.Contains("Vazirmatn", StringComparison.OrdinalIgnoreCase),
            "Expected PDF to include Dana or fallback Vazirmatn font.");

        // (FR-POL-003).
        var tampered = policy.DocumentUrl![..^2] + "xy";
        Assert.Equal(HttpStatusCode.Forbidden, (await host.Client.GetAsync(tampered)).StatusCode);

        //.
        var other = await host.GetAsync(token, $"/api/v1/me/policies/{Guid.NewGuid()}");
        Assert.Equal(HttpStatusCode.NotFound, other.StatusCode);
    }

    [Fact]
    public async Task PoliciesAreVisibleOnlyToTheirOwner()
    {
        using var host = new PolicyHost();
        var owner = await host.SignInAsync("09125550003");
        var stranger = await host.SignInAsync("09125550004");
        var (orderId, _) = await host.PaidOrderAsync(owner);
        var order = (await (await host.GetAsync(owner, $"/api/v1/me/orders/{orderId}"))
            .Content.ReadFromJsonAsync<OrderDetailResponse>())!.Data!;

        var ownList = await host.GetAsync(owner, "/api/v1/me/policies");
        var own = (await ownList.Content.ReadFromJsonAsync<PolicyListResponse>())!.Data!;
        Assert.Single(own);

        var hidden = await host.GetAsync(stranger, $"/api/v1/me/policies/{order.Policy!.Id}");
        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);

        var strangerList = await host.GetAsync(stranger, "/api/v1/me/policies");
        var empty = (await strangerList.Content.ReadFromJsonAsync<PolicyListResponse>())!.Data!;
        Assert.Empty(empty);
    }

    [Fact]
    public async Task IssuerFailureRoutesOrderToReviewWithoutPolicy()
    {
        using var host = new PolicyHost(failingIssuer: true);
        var token = await host.SignInAsync("09125550005");
        var (orderId, _) = await host.PaidOrderAsync(token);

        var order = (await (await host.GetAsync(token, $"/api/v1/me/orders/{orderId}"))
            .Content.ReadFromJsonAsync<OrderDetailResponse>())!.Data!;

        Assert.Equal("pending_review", order.Status);
        Assert.Equal("ISSUER_DOWN", order.ReviewReasonCode);
        Assert.Null(order.Policy);
        Assert.Contains(order.Events!, e => e.Type == "order.pending_review");

        var list = await host.GetAsync(token, "/api/v1/me/policies");
        Assert.Empty((await list.Content.ReadFromJsonAsync<PolicyListResponse>())!.Data!);
        Assert.Empty(host.Notifications.Sent);
    }

    private sealed class PolicyHost : IDisposable
    {
        private readonly CapturingSms _sms = new();
        private readonly WebApplicationFactory<Program> _base;
        private readonly HttpClient _client;

        public PolicyHost(bool failingIssuer = false)
        {
            var baseFactory = new InsuHubWebApplicationFactory();
            _base = baseFactory;
            Factory = baseFactory.WithWebHostBuilder(builder =>
            {
                builder.ConfigureServices(services =>
                {
                    services.RemoveAll<ISmsSender>();
                    services.AddSingleton<ISmsSender>(_sms);
                    services.RemoveAll<IPolicyNotificationSender>();
                    services.AddSingleton<IPolicyNotificationSender>(Notifications);

                    if (failingIssuer)
                    {
                        services.RemoveAll<IPolicyIssuer>();
                        foreach (var company in InsurerCodes)
                        {
                            services.AddSingleton<IPolicyIssuer>(new FailingIssuer(company));
                        }
                    }
                });
            });

            _client = Factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        }

        public WebApplicationFactory<Program> Factory { get; }

        public HttpClient Client => _client;

        public CapturingNotifications Notifications { get; } = new();

        public async Task<string> SignInAsync(string phone)
        {
            await _client.PostAsJsonAsync("/api/v1/auth/otp/request", new { tenantCode = Tenant, phoneNumber = phone });
            var verify = await _client.PostAsJsonAsync("/api/v1/auth/otp/verify",
                new { tenantCode = Tenant, phoneNumber = phone, code = _sms.LastCode });
            verify.EnsureSuccessStatusCode();
            var payload = await verify.Content.ReadFromJsonAsync<AuthResponse>();
            return payload?.Data?.AccessToken ?? throw new InvalidOperationException("No access token.");
        }

        public async Task<(string OrderId, PaymentData Payment)> PaidOrderAsync(string token)
        {
            var inquiryId = await StartAndWaitAsync(token);
            var quoteResponse = await PostAsync(token, $"/api/v1/inquiries/{inquiryId}/quotes", null);
            quoteResponse.EnsureSuccessStatusCode();
            var quotes = (await quoteResponse.Content.ReadFromJsonAsync<QuoteSetResponse>())!.Data!.Quotes!;

            var acceptResponse = await PostAsync(token, $"/api/v1/quotes/{quotes[0].Id}/accept", null);
            acceptResponse.EnsureSuccessStatusCode();
            var order = (await acceptResponse.Content.ReadFromJsonAsync<OrderResponse>())!.Data!;

            var paymentResponse = await PostAsync(token, $"/api/v1/orders/{order.Id}/payments", null, "idem-policy");
            paymentResponse.EnsureSuccessStatusCode();
            var payment = (await paymentResponse.Content.ReadFromJsonAsync<PaymentResponse>())!.Data!;

            var callback = await _client.PostAsJsonAsync("/api/v1/payments/callback/mock",
                new { authority = payment.Authority, status = "OK" });
            callback.EnsureSuccessStatusCode();

            return (order.Id, payment);
        }

        public async Task<Guid> StartAndWaitAsync(string token)
        {
            var create = new HttpRequestMessage(HttpMethod.Post, "/api/v1/inquiries")
            {
                Content = JsonContent.Create(new
                {
                    plate = "12ب345-67",
                    ownerNationalId = "0012345679",
                    birthDate = "1990-05-12",
                    mobile = "09125550001",
                    postalCode = "1234567890",
                }),
            };
            create.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            var created = await _client.SendAsync(create);
            Assert.Equal(HttpStatusCode.Accepted, created.StatusCode);
            var id = (await created.Content.ReadFromJsonAsync<InquiryResponse>())!.Data!.Id;

            for (var attempt = 0; attempt < 100; attempt++)
            {
                var current = await GetAsync(token, $"/api/v1/inquiries/{id}");
                if ((await current.Content.ReadFromJsonAsync<InquiryResponse>())?.Data?.Status == "completed")
                {
                    return id;
                }

                await Task.Delay(100);
            }

            throw new TimeoutException("Inquiry did not complete in time.");
        }

        public Task<HttpResponseMessage> PostAsync(string token, string path, object? body, string? idempotencyKey = null)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, path)
            {
                Content = body is null ? null : JsonContent.Create(body),
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (idempotencyKey is not null)
            {
                request.Headers.TryAddWithoutValidation("Idempotency-Key", idempotencyKey);
            }

            return _client.SendAsync(request);
        }

        public Task<HttpResponseMessage> GetAsync(string token, string path)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, path);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return _client.SendAsync(request);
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

    private sealed class CapturingNotifications : IPolicyNotificationSender
    {
        public List<SentNotification> Sent { get; } = [];

        public Task SendPolicyIssuedAsync(
            string phoneNumber,
            string policyNumber,
            string documentUrl,
            CancellationToken cancellationToken = default)
        {
            Sent.Add(new SentNotification(phoneNumber, policyNumber, documentUrl));
            return Task.CompletedTask;
        }
    }

    private sealed class FailingIssuer(string companyCode) : IPolicyIssuer
    {
        public string CompanyCode => companyCode;

        public Task<PolicyIssuanceResult> IssueAsync(
            PolicyIssuanceRequest request,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(PolicyIssuanceResult.Fail("ISSUER_DOWN", "شرکت بیمه پاسخ نداد."));
    }

    private sealed record SentNotification(string PhoneNumber, string PolicyNumber, string DocumentUrl);
    private sealed record AuthResponse(AuthData? Data);
    private sealed record AuthData(string? AccessToken);
    private sealed record InquiryResponse(InquiryData? Data);
    private sealed record InquiryData(Guid Id, string? Status);
    private sealed record QuoteSetResponse(QuoteSetData? Data);
    private sealed record QuoteSetData(QuoteData[]? Quotes, ExcludedData[]? Excluded);
    private sealed record QuoteData(Guid Id, string? CompanyCode);
    private sealed record ExcludedData(string CompanyCode, string ReasonCode);
    private sealed record OrderResponse(OrderData? Data);
    private sealed record OrderData(string Id);
    private sealed record PaymentResponse(PaymentData? Data);
    private sealed record PaymentData(string OrderId, string? Authority);
    private sealed record OrderDetailResponse(OrderDetailData? Data);
    private sealed record PolicyListResponse(PolicyData[]? Data);

    private sealed record OrderDetailData(
        string Id,
        string? Status,
        string? ReviewReasonCode,
        PolicyData? Policy,
        EventData[]? Events);

    private sealed record EventData(string Type);
    private sealed record PolicyData(
        Guid Id,
        string? PolicyNumber,
        string? TrackingCode,
        string? IssueMode,
        string? VehiclePlate,
        string? DocumentUrl,
        DateOnly StartsAt,
        DateOnly EndsAt);
}

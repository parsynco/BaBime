using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using InsuHub.Application.Billing;
using InsuHub.Application.Identity;
using InsuHub.Domain.Billing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace InsuHub.Api.IntegrationTests;

public sealed class OrderPaymentApiTests
{
    private const string Tenant = "demo-broker";

    [Fact]
    public async Task MonthlyCaseLimitBlocksNewOrders()
    {
        using var host = new OrderHost();
        var token = await host.SignInAsync("09124440009");

        var plans = host.Factory.Services.GetRequiredService<ISubscriptionPlanStore>();
        await plans.AddAsync(SubscriptionPlan.Create(
            "cap-one",
            "سقف یک",
            monthlyPrice: 0,
            annualPrice: 0,
            maxUsers: null,
            maxCasesPerMonth: 1,
            ocrQuota: null,
            smsQuota: null,
            modules: null));
        var subscriptions = host.Factory.Services.GetRequiredService<ITenantSubscriptionStore>();
        await subscriptions.UpsertAsync(TenantSubscription.Create(Tenant, "cap-one", "monthly"));

        await host.OrderAsync(token);

        var quoteId = await host.CheapestQuoteAsync(token);
        var blocked = await host.PostAsync(token, $"/api/v1/quotes/{quoteId}/accept", null);

        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
        var body = await blocked.Content.ReadAsStringAsync();
        Assert.Contains("PLAN_CASE_LIMIT", body, StringComparison.Ordinal);
        Assert.Contains("سقف پرونده", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnonymousCallersCannotAcceptQuotes()
    {
        using var host = new OrderHost();

        var response = await host.PostAsync(null, $"/api/v1/quotes/{Guid.NewGuid()}/accept", null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task AcceptedQuoteCreatesPendingPaymentOrderAndIsIdempotent()
    {
        using var host = new OrderHost();
        var token = await host.SignInAsync("09124440001");
        var quoteId = await host.CheapestQuoteAsync(token);

        var first = await host.PostAsync(token, $"/api/v1/quotes/{quoteId}/accept", null);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        var order = (await first.Content.ReadFromJsonAsync<OrderResponse>())!.Data!;

        Assert.Equal("pending_payment", order.Status);
        Assert.Equal(quoteId, order.QuoteId);
        Assert.True(order.TotalAmount > 0);
        Assert.Equal(TimeSpan.FromMinutes(30), order.PaymentDeadline - order.CreatedAt);

        // Quote.
        var second = await host.PostAsync(token, $"/api/v1/quotes/{quoteId}/accept", null);
        var again = (await second.Content.ReadFromJsonAsync<OrderResponse>())!.Data!;
        Assert.Equal(order.Id, again.Id);

        var list = await host.GetAsync(token, "/api/v1/me/orders");
        var orders = (await list.Content.ReadFromJsonAsync<OrderListResponse>())!.Data!;
        Assert.Single(orders);
    }

    [Fact]
    public async Task ExpiredQuoteCannotBeAccepted()
    {
        using var host = new OrderHost(new Dictionary<string, string?>
        {
            ["Pricing:QuoteLifetimeSeconds"] = "1",
        });
        var token = await host.SignInAsync("09124440002");
        var quoteId = await host.CheapestQuoteAsync(token);

        await Task.Delay(1200);

        var response = await host.PostAsync(token, $"/api/v1/quotes/{quoteId}/accept", null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("QUOTE_EXPIRED", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task StrangerCannotAcceptOrReadAnotherCustomersQuote()
    {
        using var host = new OrderHost();
        var owner = await host.SignInAsync("09124440003");
        var stranger = await host.SignInAsync("09124440004");
        var quoteId = await host.CheapestQuoteAsync(owner);

        var accept = await host.PostAsync(stranger, $"/api/v1/quotes/{quoteId}/accept", null);
        Assert.Equal(HttpStatusCode.NotFound, accept.StatusCode);

        var created = await host.PostAsync(owner, $"/api/v1/quotes/{quoteId}/accept", null);
        var order = (await created.Content.ReadFromJsonAsync<OrderResponse>())!.Data!;

        var read = await host.GetAsync(stranger, $"/api/v1/me/orders/{order.Id}");
        Assert.Equal(HttpStatusCode.NotFound, read.StatusCode);
    }

    [Fact]
    public async Task PaymentRequiresIdempotencyKey()
    {
        using var host = new OrderHost();
        var token = await host.SignInAsync("09124440005");
        var orderId = await host.OrderAsync(token);

        var response = await host.PostAsync(token, $"/api/v1/orders/{orderId}/payments", null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("PAYMENT_IDEMPOTENCY_KEY_REQUIRED", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task SameIdempotencyKeyReusesSinglePayment()
    {
        using var host = new OrderHost();
        var token = await host.SignInAsync("09124440006");
        var orderId = await host.OrderAsync(token);

        var first = await host.PostAsync(token, $"/api/v1/orders/{orderId}/payments", null, "idem-a");
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var payment = (await first.Content.ReadFromJsonAsync<PaymentResponse>())!.Data!;

        var second = await host.PostAsync(token, $"/api/v1/orders/{orderId}/payments", null, "idem-a");
        var replay = (await second.Content.ReadFromJsonAsync<PaymentResponse>())!.Data!;

        Assert.Equal(payment.PaymentId, replay.PaymentId);
        Assert.Equal(payment.RedirectUrl, replay.RedirectUrl);
        Assert.Equal("mock", payment.Gateway);
        Assert.Contains("authority=", payment.RedirectUrl, StringComparison.Ordinal);

        var detail = await host.GetAsync(token, $"/api/v1/me/orders/{orderId}");
        var order = (await detail.Content.ReadFromJsonAsync<OrderDetailResponse>())!.Data!;
        Assert.Single(order.Payments!);
    }

    [Fact]
    public async Task IdempotencyKeyCannotBeReusedForAnotherOrder()
    {
        using var host = new OrderHost();
        var token = await host.SignInAsync("09124440010");
        var firstOrder = await host.OrderAsync(token);
        var secondOrder = await host.OrderAsync(token);

        (await host.PostAsync(token, $"/api/v1/orders/{firstOrder}/payments", null, "shared-key"))
            .EnsureSuccessStatusCode();

        var reused = await host.PostAsync(token, $"/api/v1/orders/{secondOrder}/payments", null, "shared-key");

        Assert.Equal(HttpStatusCode.Conflict, reused.StatusCode);
        Assert.Contains("PAYMENT_IDEMPOTENCY_KEY_REUSED", await reused.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task VerifiedCallbackMarksOrderPaidAndIsReplayable()
    {
        using var host = new OrderHost();
        var token = await host.SignInAsync("09124440007");
        var orderId = await host.OrderAsync(token);
        var payment = await host.PayAsync(token, orderId, "idem-b");

        var callback = await host.CallbackAsync(payment.Authority!, "OK");
        Assert.Equal(HttpStatusCode.OK, callback.StatusCode);
        var result = (await callback.Content.ReadFromJsonAsync<CallbackResponse>())!.Data!;
        Assert.Equal("verified", result.Status);
        // S6..
        Assert.Equal("issued", result.OrderStatus);
        Assert.StartsWith("MOCKREF-", result.ReferenceId, StringComparison.Ordinal);

        // callback.
        var replay = await host.CallbackAsync(payment.Authority!, "OK");
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);

        var detail = await host.GetAsync(token, $"/api/v1/me/orders/{orderId}");
        var order = (await detail.Content.ReadFromJsonAsync<OrderDetailResponse>())!.Data!;
        Assert.Equal("issued", order.Status);
        Assert.Equal(payment.PaymentId, order.PaymentId);
        Assert.Contains(order.Events!, e => e.Type == "payment.verified");

        // /.
        var secondAttempt = await host.PostAsync(token, $"/api/v1/orders/{orderId}/payments", null, "idem-c");
        Assert.Equal(HttpStatusCode.Conflict, secondAttempt.StatusCode);
        Assert.Contains("ORDER_", await secondAttempt.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task PilotJourneyIssuesPolicyAndServesPdfDocument()
    {
        using var host = new OrderHost();
        var token = await host.SignInAsync("09124440011");
        var orderId = await host.OrderAsync(token);
        var payment = await host.PayAsync(token, orderId, "idem-pilot");

        var callback = await host.CallbackAsync(payment.Authority!, "OK");
        Assert.Equal(HttpStatusCode.OK, callback.StatusCode);

        var detail = await host.GetAsync(token, $"/api/v1/me/orders/{orderId}");
        var order = (await detail.Content.ReadFromJsonAsync<OrderDetailResponse>())!.Data!;
        Assert.Equal("issued", order.Status);
        Assert.NotNull(order.Policy);
        Assert.False(string.IsNullOrWhiteSpace(order.Policy!.PolicyNumber));

        var policies = await host.GetAsync(token, "/api/v1/me/policies");
        var list = (await policies.Content.ReadFromJsonAsync<PolicyListResponse>())!.Data!;
        Assert.Single(list);
        Assert.Equal(order.Policy.Id, list[0].Id);

        // PDF URL (FR-POL-002/003).
        Assert.NotNull(list[0].DocumentUrl);
        var document = await host.Client.GetAsync(list[0].DocumentUrl);
        Assert.Equal(HttpStatusCode.OK, document.StatusCode);
        var pdf = await document.Content.ReadAsByteArrayAsync();
        Assert.StartsWith("%PDF", System.Text.Encoding.Latin1.GetString(pdf, 0, 4), StringComparison.Ordinal);
    }

    [Fact]
    public async Task FailedCallbackLeavesOrderUnpaid()
    {
        using var host = new OrderHost();
        var token = await host.SignInAsync("09124440008");
        var orderId = await host.OrderAsync(token);
        var payment = await host.PayAsync(token, orderId, "idem-d");

        var callback = await host.CallbackAsync(payment.Authority!, "FAILED");
        Assert.Equal(HttpStatusCode.Conflict, callback.StatusCode);

        var detail = await host.GetAsync(token, $"/api/v1/me/orders/{orderId}");
        var order = (await detail.Content.ReadFromJsonAsync<OrderDetailResponse>())!.Data!;
        Assert.Equal("pending_payment", order.Status);
        Assert.Contains(order.Payments!, p => p.Status == "failed");
    }

    [Fact]
    public async Task UnknownAuthorityIsRejected()
    {
        using var host = new OrderHost();

        var response = await host.CallbackAsync("MOCK-does-not-exist", "OK");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task CombinedQuoteIssuesThirdPartyAndBodyPoliciesWithOnePayment()
    {
        using var host = new OrderHost();
        var token = await host.SignInAsync("09124440014");
        var inquiryId = await host.StartAndWaitAsync(token, new
        {
            plate = "12ب345-68",
            ownerNationalId = "0012345679",
            birthDate = "1990-05-12",
            mobile = "09124440014",
            postalCode = "1234567890",
        });

        var thirdResponse = await host.PostAsync(token, $"/api/v1/inquiries/{inquiryId}/quotes", null);
        thirdResponse.EnsureSuccessStatusCode();
        using var thirdJson = JsonDocument.Parse(await thirdResponse.Content.ReadAsStringAsync());
        var third = thirdJson.RootElement.GetProperty("data").GetProperty("quotes")[0];
        var thirdId = third.GetProperty("id").GetGuid();
        var thirdAmount = third.GetProperty("totalAmount").GetInt64();
        var company = third.GetProperty("companyCode").GetString();

        var bodyResponse = await host.PostAsync(
            token, $"/api/v1/inquiries/{inquiryId}/quotes?product=body", null);
        bodyResponse.EnsureSuccessStatusCode();
        using var bodyJson = JsonDocument.Parse(await bodyResponse.Content.ReadAsStringAsync());
        var bodyQuote = bodyJson.RootElement.GetProperty("data").GetProperty("quotes")
            .EnumerateArray()
            .First(quote => quote.GetProperty("companyCode").GetString() == company);
        var bodyId = bodyQuote.GetProperty("id").GetGuid();
        var bodyAmount = bodyQuote.GetProperty("totalAmount").GetInt64();

        var accept = await host.PostAsync(
            token,
            $"/api/v1/quotes/{thirdId}/accept?additionalQuoteId={bodyId}",
            null);
        accept.EnsureSuccessStatusCode();
        using var orderJson = JsonDocument.Parse(await accept.Content.ReadAsStringAsync());
        var order = orderJson.RootElement.GetProperty("data");
        var orderId = order.GetProperty("id").GetString()!;
        Assert.Equal(bodyId, order.GetProperty("additionalQuoteId").GetGuid());
        Assert.Equal(bodyAmount, order.GetProperty("additionalAmount").GetInt64());
        Assert.Equal(thirdAmount + bodyAmount, order.GetProperty("totalAmount").GetInt64());

        var payment = await host.PayAsync(token, orderId, "idem-combined");
        var callback = await host.CallbackAsync(payment.Authority!, "OK");
        Assert.Equal(HttpStatusCode.OK, callback.StatusCode);

        var policies = await host.GetAsync(token, "/api/v1/me/policies");
        using var policiesJson = JsonDocument.Parse(await policies.Content.ReadAsStringAsync());
        Assert.Equal(2, policiesJson.RootElement.GetProperty("data").GetArrayLength());
    }

    [Fact]
    public async Task PaymentAttemptsAreLimitedPerOrder()
    {
        using var host = new OrderHost(new Dictionary<string, string?>
        {
            ["Orders:MaxPaymentAttempts"] = "1",
        });
        var token = await host.SignInAsync("09124440009");
        var orderId = await host.OrderAsync(token);

        var first = await host.PostAsync(token, $"/api/v1/orders/{orderId}/payments", null, "idem-e");
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        var second = await host.PostAsync(token, $"/api/v1/orders/{orderId}/payments", null, "idem-f");
        Assert.Equal((HttpStatusCode)429, second.StatusCode);
        Assert.Contains("PAYMENT_ATTEMPT_LIMIT", await second.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    private sealed class OrderHost : IDisposable
    {
        private readonly CapturingSms _sms = new();
        private readonly WebApplicationFactory<Program> _base;
        private readonly HttpClient _client;

        public OrderHost(Dictionary<string, string?>? config = null)
        {
            var baseFactory = new InsuHubWebApplicationFactory();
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
            await _client.PostAsJsonAsync("/api/v1/auth/otp/request", new { tenantCode = Tenant, phoneNumber = phone });
            var verify = await _client.PostAsJsonAsync("/api/v1/auth/otp/verify",
                new { tenantCode = Tenant, phoneNumber = phone, code = _sms.LastCode });
            verify.EnsureSuccessStatusCode();
            var payload = await verify.Content.ReadFromJsonAsync<AuthResponse>();
            return payload?.Data?.AccessToken ?? throw new InvalidOperationException("No access token.");
        }

        public async Task<Guid> CheapestQuoteAsync(string token)
        {
            var inquiryId = await StartAndWaitAsync(token, new
            {
                plate = "12ب345-67",
                ownerNationalId = "0012345679",
                birthDate = "1990-05-12",
                mobile = "09124440001",
                postalCode = "1234567890",
            });

            var response = await PostAsync(token, $"/api/v1/inquiries/{inquiryId}/quotes", null);
            response.EnsureSuccessStatusCode();
            var payload = await response.Content.ReadFromJsonAsync<QuoteSetResponse>();
            return payload!.Data!.Quotes![0].Id;
        }

        public async Task<string> OrderAsync(string token)
        {
            var quoteId = await CheapestQuoteAsync(token);
            var response = await PostAsync(token, $"/api/v1/quotes/{quoteId}/accept", null);
            response.EnsureSuccessStatusCode();
            return (await response.Content.ReadFromJsonAsync<OrderResponse>())!.Data!.Id;
        }

        public async Task<PaymentData> PayAsync(string token, string orderId, string idempotencyKey)
        {
            var response = await PostAsync(token, $"/api/v1/orders/{orderId}/payments", null, idempotencyKey);
            response.EnsureSuccessStatusCode();
            return (await response.Content.ReadFromJsonAsync<PaymentResponse>())!.Data!;
        }

        public Task<HttpResponseMessage> CallbackAsync(string authority, string status) =>
            _client.PostAsJsonAsync("/api/v1/payments/callback/mock", new { authority, status });

        public async Task<Guid> StartAndWaitAsync(string token, object payload)
        {
            var create = new HttpRequestMessage(HttpMethod.Post, "/api/v1/inquiries") { Content = JsonContent.Create(payload) };
            create.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            var created = await _client.SendAsync(create);
            Assert.Equal(HttpStatusCode.Accepted, created.StatusCode);
            var started = await created.Content.ReadFromJsonAsync<InquiryResponse>();
            var id = started!.Data!.Id;

            for (var attempt = 0; attempt < 100; attempt++)
            {
                var current = await GetAsync(token, $"/api/v1/inquiries/{id}");
                var body = await current.Content.ReadFromJsonAsync<InquiryResponse>();
                if (body?.Data?.Status == "completed")
                {
                    return id;
                }

                await Task.Delay(100);
            }

            throw new TimeoutException("Inquiry did not complete in time.");
        }

        public Task<HttpResponseMessage> PostAsync(string? token, string path, object? body, string? idempotencyKey = null)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, path)
            {
                Content = body is null ? null : JsonContent.Create(body),
            };

            if (token is not null)
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            }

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

    private sealed record AuthResponse(AuthData? Data);
    private sealed record AuthData(string? AccessToken);
    private sealed record InquiryResponse(InquiryData? Data);
    private sealed record InquiryData(Guid Id, string? Status);
    private sealed record QuoteSetResponse(QuoteSetData? Data);
    private sealed record QuoteSetData(QuoteData[]? Quotes);
    private sealed record QuoteData(Guid Id);
    private sealed record OrderResponse(OrderData? Data);
    private sealed record OrderListResponse(OrderData[]? Data);
    private sealed record OrderDetailResponse(OrderDetailData? Data);

    private sealed record OrderData(
        string Id,
        long OrderNo,
        string? Status,
        Guid QuoteId,
        long TotalAmount,
        DateTimeOffset CreatedAt,
        DateTimeOffset? PaymentDeadline,
        DateTimeOffset? PaidAt,
        Guid? PaymentId);

    private sealed record OrderDetailData(
        string Id,
        string? Status,
        Guid? PaymentId,
        EventData[]? Events,
        PaymentDetailData[]? Payments,
        PolicyData? Policy);

    private sealed record PolicyData(Guid Id, string? PolicyNumber, string? DocumentUrl);
    private sealed record PolicyListResponse(PolicyData[]? Data);

    private sealed record EventData(string Type, string? From, string? To, string ActorType);
    private sealed record PaymentDetailData(Guid Id, string? Status, string? ReferenceId);
    private sealed record PaymentResponse(PaymentData? Data);
    private sealed record PaymentData(Guid PaymentId, string OrderId, string? Status, long Amount, string? Gateway, string? RedirectUrl, string? Authority);
    private sealed record CallbackResponse(CallbackData? Data);
    private sealed record CallbackData(Guid PaymentId, string OrderId, string? Status, string? OrderStatus, string? ReferenceId);
}

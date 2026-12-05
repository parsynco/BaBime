using System.Net;
using System.Text;
using System.Text.Json;
using InsuHub.Application.Orders;
using InsuHub.Infrastructure.Orders;
using Microsoft.Extensions.Logging.Abstractions;

namespace InsuHub.Api.IntegrationTests;

public sealed class ZarinPalGatewayTests
{
    private static readonly ZarinPalOptions Options = new()
    {
        MerchantId = "merchant-123",
        BaseUrl = "https://sandbox.zarinpal.test",
        CallbackUrl = "https://app.test/api/v1/payments/callback/zarinpal",
    };

    [Fact]
    public async Task RequestSendsRialAmountAndReturnsStartPayUrl()
    {
        var handler = new StubHandler(
            """{"data":{"code":100,"authority":"A00000000000000000000000000212345678"},"errors":[]}""");
        var gateway = CreateGateway(handler);

        var result = await gateway.RequestAsync(new GatewayPaymentRequest(
            Guid.NewGuid(), "demo-broker", 39_200_000, "سفارش 1001", "/callback"));

        Assert.True(result.Succeeded);
        Assert.Equal("A00000000000000000000000000212345678", result.Authority);
        Assert.Equal(
            "https://www.zarinpal.com/pg/StartPay/A00000000000000000000000000212345678",
            result.RedirectUrl);

        var sent = handler.Requests.Single();
        Assert.Equal("https://sandbox.zarinpal.test/pg/v4/payment/request.json", sent.Uri);
        using var json = JsonDocument.Parse(sent.Body);
        Assert.Equal("merchant-123", json.RootElement.GetProperty("merchant_id").GetString());
        Assert.Equal(39_200_000, json.RootElement.GetProperty("amount").GetInt64());
        Assert.Equal("IRR", json.RootElement.GetProperty("currency").GetString());
        // callback.
        Assert.Equal(Options.CallbackUrl, json.RootElement.GetProperty("callback_url").GetString());
    }

    [Theory]
    [InlineData(100)]
    [InlineData(101)]
    public async Task VerifyAcceptsSuccessAndAlreadyVerified(int code)
    {
        var handler = new StubHandler(
            $$"""{"data":{"code":{{code}},"ref_id":201,"amount":39200000},"errors":[]}""");
        var gateway = CreateGateway(handler);

        var result = await gateway.VerifyAsync("A0001", 39_200_000);

        Assert.True(result.Succeeded);
        Assert.Equal("201", result.ReferenceId);
        Assert.Equal("https://sandbox.zarinpal.test/pg/v4/payment/verify.json", handler.Requests.Single().Uri);
    }

    [Fact]
    public async Task VerifyRejectsFailureCode()
    {
        var handler = new StubHandler(
            """{"data":[],"errors":{"code":-51,"message":"Session is not valid"}}""");
        var gateway = CreateGateway(handler);

        var result = await gateway.VerifyAsync("A0001", 39_200_000);

        Assert.False(result.Succeeded);
        Assert.Equal("PAYMENT_VERIFY_FAILED", result.ErrorCode);
    }

    [Fact]
    public async Task VerifyRejectsAmountMismatch()
    {
        var handler = new StubHandler("""{"data":{"code":100,"ref_id":201,"amount":1000}}""");
        var gateway = CreateGateway(handler);

        var result = await gateway.VerifyAsync("A0001", 39_200_000);

        Assert.False(result.Succeeded);
        Assert.Equal("PAYMENT_AMOUNT_MISMATCH", result.ErrorCode);
    }

    [Fact]
    public async Task RefundCallsReverseEndpointAndReturnsReference()
    {
        var handler = new StubHandler(
            """{"data":{"code":100,"ref_id":301},"errors":[]}""");
        var gateway = CreateGateway(handler);

        var result = await gateway.RefundAsync("A0001", 39_200_000);

        Assert.True(result.Succeeded);
        Assert.Equal("301", result.RefundReferenceId);
        var sent = handler.Requests.Single();
        Assert.Equal("https://sandbox.zarinpal.test/pg/v4/payment/reverse.json", sent.Uri);
        using var json = JsonDocument.Parse(sent.Body);
        Assert.Equal("merchant-123", json.RootElement.GetProperty("merchant_id").GetString());
        Assert.Equal("A0001", json.RootElement.GetProperty("authority").GetString());
    }

    [Fact]
    public async Task RefundFailureReturnsGatewayError()
    {
        var handler = new StubHandler(
            """{"data":[],"errors":{"code":-54,"message":"Invalid authority"}}""");
        var gateway = CreateGateway(handler);

        var result = await gateway.RefundAsync("A0001", 39_200_000);

        Assert.False(result.Succeeded);
        Assert.Equal("PAYMENT_REFUND_FAILED", result.ErrorCode);
        Assert.Equal("Invalid authority", result.ErrorMessage);
    }

    [Fact]
    public async Task TransportFailureIsReportedAsUnavailable()
    {
        var gateway = CreateGateway(new ThrowingHandler());

        var result = await gateway.VerifyAsync("A0001", 39_200_000);

        Assert.False(result.Succeeded);
        Assert.Equal("INTEGRATION_UNAVAILABLE", result.ErrorCode);
    }

    [Fact]
    public async Task MissingMerchantIdFailsFast()
    {
        var gateway = new ZarinPalPaymentGateway(
            new HttpClient(new StubHandler("{}")),
            new ZarinPalOptions(),
            NullLogger<ZarinPalPaymentGateway>.Instance);

        var result = await gateway.RequestAsync(new GatewayPaymentRequest(
            Guid.NewGuid(), "demo", 1000, "test", "/cb"));

        Assert.False(result.Succeeded);
        Assert.Equal("GATEWAY_NOT_CONFIGURED", result.ErrorCode);
    }

    private static ZarinPalPaymentGateway CreateGateway(HttpMessageHandler handler) =>
        new(new HttpClient(handler), Options, NullLogger<ZarinPalPaymentGateway>.Instance);

    private sealed record CapturedRequest(string Uri, string Body);

    private sealed class StubHandler(string responseJson) : HttpMessageHandler
    {
        public List<CapturedRequest> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add(new CapturedRequest(request.RequestUri!.ToString(), body));

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(responseJson, Encoding.UTF8, "application/json"),
            };
        }
    }

    private sealed class ThrowingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new HttpRequestException("connection refused");
    }
}

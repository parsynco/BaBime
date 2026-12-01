using System.Net;
using System.Text;
using System.Text.Json;
using Babimeh.Infrastructure.Notifications;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Babimeh.Api.IntegrationTests;

public sealed class SmsSenderTests
{
    [Fact]
    public async Task KavenegarSendsOtpThroughRestApi()
    {
        var handler = new CapturingHandler(
            HttpStatusCode.OK,
            """{"return":{"status":200,"message":"ok"}}""");
        var sender = CreateSender(handler, "kavenegar");

        await sender.SendOtpAsync("09121234567", "12345");

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.StartsWith("https://api.kavenegar.com/v1/test-key/sms/send.json", request.Url, StringComparison.Ordinal);
        Assert.Contains("receptor=09121234567", request.Url, StringComparison.Ordinal);
        Assert.Contains("sender=10004346", request.Url, StringComparison.Ordinal);
        Assert.Contains(Uri.EscapeDataString("12345"), request.Url, StringComparison.Ordinal);
        Assert.Contains(Uri.EscapeDataString("کد ورود"), request.Url, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SmsIrSendsBulkMessageWithApiKeyHeader()
    {
        var handler = new CapturingHandler(HttpStatusCode.OK, """{"status":1,"message":"ok"}""");
        var sender = CreateSender(handler, "smsir");

        await sender.SendAsync("989121234567", "بیمه‌نامه صادر شد.");

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.sms.ir/v1/send/bulk", request.Url);
        Assert.Equal("test-key", request.ApiKey);

        using var payload = JsonDocument.Parse(request.Body!);
        Assert.Equal("10004346", payload.RootElement.GetProperty("lineNumber").GetString());
        Assert.Equal("بیمه‌نامه صادر شد.", payload.RootElement.GetProperty("messageText").GetString());
        Assert.Equal("09121234567", payload.RootElement.GetProperty("mobiles")[0].GetString());
    }

    [Fact]
    public async Task ProviderRejectionSurfacesAsHttpError()
    {
        var handler = new CapturingHandler(
            HttpStatusCode.OK,
            """{"return":{"status":411,"message":"invalid receptor"}}""");
        var sender = CreateSender(handler, "kavenegar");

        var error = await Assert.ThrowsAsync<HttpRequestException>(
            () => sender.SendOtpAsync("09121234567", "12345"));

        Assert.Contains("411", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NonSuccessHttpStatusIsReported()
    {
        var handler = new CapturingHandler(HttpStatusCode.Unauthorized, "denied");
        var sender = CreateSender(handler, "smsir");

        var error = await Assert.ThrowsAsync<HttpRequestException>(
            () => sender.SendOtpAsync("09121234567", "12345"));

        Assert.Contains("401", error.Message, StringComparison.Ordinal);
    }

    private static HttpSmsSender CreateSender(HttpMessageHandler handler, string provider)
    {
        var options = Options.Create(new SmsOptions
        {
            Provider = provider,
            ApiKey = "test-key",
            Sender = "10004346",
        });

        return new HttpSmsSender(
            new HttpClient(handler),
            options,
            NullLogger<HttpSmsSender>.Instance);
    }

    private sealed class CapturingHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public List<CapturedRequest> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var payload = request.Content is null
                ? null
                : await request.Content.ReadAsStringAsync(cancellationToken);

            Requests.Add(new CapturedRequest(
                request.Method,
                request.RequestUri?.AbsoluteUri ?? string.Empty,
                payload,
                request.Headers.TryGetValues("x-api-key", out var keys) ? keys.FirstOrDefault() : null));

            return new HttpResponseMessage(status)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            };
        }
    }

    private sealed record CapturedRequest(
        HttpMethod Method,
        string Url,
        string? Body,
        string? ApiKey);
}

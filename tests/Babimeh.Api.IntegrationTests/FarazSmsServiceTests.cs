using System.Net;
using System.Text;
using System.Text.Json;
using Babimeh.Application.Notifications;
using Babimeh.Infrastructure.Notifications;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Babimeh.Api.IntegrationTests;

public sealed class FarazSmsServiceTests
{
    [Fact]
    public async Task PatternSendUsesApiKeyHeaderAndSnakeCaseBody()
    {
        var handler = new CapturingHandler(HttpStatusCode.OK, """{"status":"success","message":"ok","data":123456}""");
        var service = CreateService(handler);

        var result = await service.SendPatternAsync(new FarazSmsPatternRequest(
            "09121234567",
            "otp-pattern",
            new Dictionary<string, string> { ["code"] = "12345" }));

        Assert.True(result.Succeeded);
        Assert.Equal("123456", result.RequestId);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.iranpayamak.com/ws/v1/sms/pattern", request.Url);
        Assert.Equal("test-key", request.ApiKey);

        using var payload = JsonDocument.Parse(request.Body!);
        Assert.Equal("otp-pattern", payload.RootElement.GetProperty("code").GetString());
        Assert.Equal("09121234567", payload.RootElement.GetProperty("recipient").GetString());
        Assert.Equal("10004346", payload.RootElement.GetProperty("line_number").GetString());
        Assert.Equal("english", payload.RootElement.GetProperty("number_format").GetString());
        Assert.Equal("12345", payload.RootElement.GetProperty("attributes").GetProperty("code").GetString());
    }

    [Fact]
    public async Task OtpUsesConfiguredPatternCode()
    {
        var handler = new CapturingHandler(HttpStatusCode.OK, """{"status":"success","message":"ok","data":42}""");
        var service = CreateService(handler, new SmsOptions
        {
            Provider = "farazsms",
            ApiKey = "test-key",
            Sender = "10004346",
            OtpPatternCode = "login-pattern",
            OtpPatternVariable = "otp",
        });

        await service.SendOtpAsync("09121234567", "98765");

        var request = Assert.Single(handler.Requests);
        Assert.EndsWith("/ws/v1/sms/pattern", request.Url, StringComparison.Ordinal);
        using var payload = JsonDocument.Parse(request.Body!);
        Assert.Equal("login-pattern", payload.RootElement.GetProperty("code").GetString());
        Assert.Equal("98765", payload.RootElement.GetProperty("attributes").GetProperty("otp").GetString());
    }

    [Fact]
    public async Task FreeFormSendUsesPeerToPeerEndpoint()
    {
        var handler = new CapturingHandler(HttpStatusCode.OK, """{"status":"success","message":"ok","data":[77]}""");
        var service = CreateService(handler);

        await service.SendAsync("989121234567", "بیمه‌نامه صادر شد.");

        var request = Assert.Single(handler.Requests);
        Assert.EndsWith("/ws/v1/sms/peer-to-peer", request.Url, StringComparison.Ordinal);

        using var payload = JsonDocument.Parse(request.Body!);
        var peer = payload.RootElement.GetProperty("peers")[0];
        Assert.Equal("بیمه‌نامه صادر شد.", peer.GetProperty("text").GetString());
        Assert.Equal("989121234567", peer.GetProperty("recipients")[0].GetString());
    }

    [Fact]
    public async Task BalanceIsParsedFromEnvelope()
    {
        var handler = new CapturingHandler(
            HttpStatusCode.OK,
            """{"status":"success","message":"ok","data":{"balanceAmount":150000,"balanceCount":5000}}""");
        var service = CreateService(handler);

        var result = await service.GetBalanceAsync();

        Assert.True(result.Succeeded);
        Assert.Equal(150000, result.BalanceAmount);
        Assert.Equal(5000, result.BalanceCount);
        Assert.Equal("https://api.iranpayamak.com/ws/v1/account/balance", Assert.Single(handler.Requests).Url);
    }

    [Fact]
    public async Task ProviderRejectionIsReturnedAsFailedResult()
    {
        var handler = new CapturingHandler(
            HttpStatusCode.OK,
            """{"status":"error","message":"Invalid recipient","data":null}""");
        var service = CreateService(handler);

        var result = await service.SendPatternAsync(new FarazSmsPatternRequest("09121234567", "otp-pattern"));

        Assert.False(result.Succeeded);
        Assert.Equal("error", result.ErrorCode);
        Assert.Contains("Invalid recipient", result.ErrorMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ServerErrorsAreRetriedBeforeFailing()
    {
        var handler = new CapturingHandler(HttpStatusCode.InternalServerError, "boom");
        var service = CreateService(handler);

        var result = await service.SendPatternAsync(new FarazSmsPatternRequest("09121234567", "otp-pattern"));

        Assert.False(result.Succeeded);
        Assert.Equal("FARAZSMS_UNAVAILABLE", result.ErrorCode);
        Assert.Equal(3, handler.Requests.Count);
    }

    [Fact]
    public async Task OtpSendThrowsWhenProviderRejects()
    {
        var handler = new CapturingHandler(
            HttpStatusCode.OK,
            """{"status":"error","message":"Invalid recipient","data":null}""");
        var service = CreateService(handler);

        await Assert.ThrowsAnyAsync<Exception>(() => service.SendOtpAsync("09121234567", "12345"));
    }

    private static FarazSmsService CreateService(HttpMessageHandler handler, SmsOptions? options = null)
    {
        options ??= new SmsOptions
        {
            Provider = "farazsms",
            ApiKey = "test-key",
            Sender = "10004346",
        };

        return new FarazSmsService(
            new HttpClient(handler),
            Options.Create(options),
            NullLogger<FarazSmsService>.Instance);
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
                request.Headers.TryGetValues("Api-Key", out var keys) ? keys.FirstOrDefault() : null));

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

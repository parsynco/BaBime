using System.Net;
using System.Text;
using Babimeh.Application.Inquiries;
using Babimeh.Domain.Inquiries;
using Babimeh.Infrastructure.Inquiries;

namespace Babimeh.Api.IntegrationTests;

/// <summary>
/// provider <see cref="VerificationOutcome"/>:
/// (5xx/408/429/ /timeout) degrade.
/// </summary>
public sealed class HttpVerificationAdapterTests
{
    [Fact]
    public async Task SuccessResponseIsFlattened()
    {
        var adapter = Adapter((_, _) => Task.FromResult(Json(
            HttpStatusCode.OK,
            """{"success":true,"data":{"ownerMatch":true,"noClaimDiscountPercent":25,"insurer":"الف"}}""")));

        var outcome = await adapter.VerifyAsync(Request());

        Assert.True(outcome.Succeeded);
        Assert.Equal(VerificationFailure.None, outcome.Failure);
        Assert.Equal("true", outcome.Data["ownerMatch"]);
        Assert.Equal("25", outcome.Data["noClaimDiscountPercent"]);
        Assert.Equal("الف", outcome.Data["insurer"]);
    }

    [Fact]
    public async Task ServerErrorIsTransient()
    {
        var adapter = Adapter((_, _) => Task.FromResult(Json(HttpStatusCode.ServiceUnavailable, "{}")));

        var outcome = await adapter.VerifyAsync(Request());

        Assert.False(outcome.Succeeded);
        Assert.Equal(VerificationFailure.Transient, outcome.Failure);
        Assert.Equal("INTEGRATION_UNAVAILABLE", outcome.ErrorCode);
    }

    [Fact]
    public async Task ClientErrorIsDefinitive()
    {
        var adapter = Adapter((_, _) => Task.FromResult(Json(HttpStatusCode.NotFound, "{}")));

        var outcome = await adapter.VerifyAsync(Request());

        Assert.False(outcome.Succeeded);
        Assert.Equal(VerificationFailure.Definite, outcome.Failure);
    }

    [Fact]
    public async Task NegativeBusinessAnswerIsDefinitive()
    {
        var adapter = Adapter((_, _) => Task.FromResult(Json(
            HttpStatusCode.OK,
            """{"success":false,"error":{"code":"IDENTITY_NOT_FOUND","message":"یافت نشد"}}""")));

        var outcome = await adapter.VerifyAsync(Request());

        Assert.False(outcome.Succeeded);
        Assert.Equal(VerificationFailure.Definite, outcome.Failure);
        Assert.Equal("IDENTITY_NOT_FOUND", outcome.ErrorCode);
        Assert.Equal("یافت نشد", outcome.ErrorMessage);
    }

    [Fact]
    public async Task ApiKeyIsSentInHeader()
    {
        string? apiKey = null;
        var adapter = new HttpIdentityAdapter(
            new StubFactory(new StubHandler((request, _) =>
            {
                apiKey = request.Headers.TryGetValues("X-Api-Key", out var values) ? values.Single() : null;
                return Task.FromResult(Json(HttpStatusCode.OK, """{"success":true,"data":{}}"""));
            })),
            Options("secret-key"));

        await adapter.VerifyAsync(Request());

        Assert.Equal("secret-key", apiKey);
    }

    private static HttpIdentityAdapter Adapter(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder) =>
        new(new StubFactory(new StubHandler(responder)), Options(null));

    private static VerificationProviderOptions Options(string? apiKey) => new()
    {
        Enabled = true,
        BaseUrl = "https://provider.example.test",
        ApiKey = apiKey,
        Name = "test-provider",
    };

    private static VerificationRequest Request() => new(
        "demo-broker",
        Guid.NewGuid(),
        InquiryInput.Create("12ب345-67", "0012345679", "1990-05-12", "09120001111", "1234567890"));

    private static HttpResponseMessage Json(HttpStatusCode status, string body) => new(status)
    {
        Content = new StringContent(body, Encoding.UTF8, "application/json"),
    };

    private sealed class StubFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private sealed class StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            responder(request, cancellationToken);
    }
}

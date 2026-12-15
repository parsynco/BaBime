using System.Net;
using System.Text;
using InsuHub.Application.Policies;
using InsuHub.Infrastructure.Policies;

namespace InsuHub.Api.IntegrationTests;

public sealed class P2InsurerIssuanceTests
{
    [Fact]
    public async Task HttpIssuanceAdapterReturnsPolicyNumber()
    {
        var adapter = new HttpInsurerIssuer(
            new StubFactory(new FakeHandler((request, _) =>
            {
                Assert.Contains("/issue", request.RequestUri!.ToString(), StringComparison.OrdinalIgnoreCase);
                Assert.Equal("secret-key", request.Headers.GetValues("X-Api-Key").Single());
                return Task.FromResult(Json(HttpStatusCode.OK,
                    "{\"success\":true,\"data\":{\"policyNumber\":\"POL-REAL-1\",\"trackingCode\":\"TRK-REAL-1\"}}"));
            })),
            new InsurerIssuanceOptions { Enabled = true, BaseUrl = "https://insurer.example.test", ApiKey = "secret-key" },
            "company-a");

        var result = await adapter.IssueAsync(Request());

        Assert.True(result.Succeeded);
        Assert.Equal("POL-REAL-1", result.PolicyNumber);
        Assert.Equal("TRK-REAL-1", result.TrackingCode);
    }

    [Fact]
    public async Task HttpIssuanceAdapterMapsBusinessRejection()
    {
        var adapter = new HttpInsurerIssuer(
            new StubFactory(new FakeHandler((_, _) => Task.FromResult(Json(HttpStatusCode.OK,
                "{\"success\":false,\"error\":{\"code\":\"NO_COVERAGE\",\"message\":\"No cover for this plate.\"}}")))),
            new InsurerIssuanceOptions { Enabled = true, BaseUrl = "https://insurer.example.test" },
            "company-a");

        var result = await adapter.IssueAsync(Request());

        Assert.False(result.Succeeded);
        Assert.Equal("NO_COVERAGE", result.ErrorCode);
        Assert.Equal("No cover for this plate.", result.ErrorMessage);
    }

    [Fact]
    public async Task HttpIssuanceAdapterUnavailableOnServerError()
    {
        var adapter = new HttpInsurerIssuer(
            new StubFactory(new FakeHandler((_, _) => Task.FromResult(Json(HttpStatusCode.BadGateway, "{}")))),
            new InsurerIssuanceOptions { Enabled = true, BaseUrl = "https://insurer.example.test" },
            "company-a");

        var result = await adapter.IssueAsync(Request());

        Assert.False(result.Succeeded);
        Assert.Equal("ISSUER_UNAVAILABLE", result.ErrorCode);
    }

    private static PolicyIssuanceRequest Request() => new(
        "demo-broker", "ORD-1", "company-a", "Company A", 5_000_000, "third-party",
        new DateOnly(2026, 1, 1), new DateOnly(2027, 1, 1));

    private static HttpResponseMessage Json(HttpStatusCode status, string body) => new(status)
    {
        Content = new StringContent(body, Encoding.UTF8, "application/json"),
    };

    private sealed class StubFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private sealed class FakeHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            responder(request, cancellationToken);
    }
}

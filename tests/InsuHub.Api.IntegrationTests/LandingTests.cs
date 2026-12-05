using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace InsuHub.Api.IntegrationTests;

public sealed class LandingTests : IClassFixture<InsuHubWebApplicationFactory>
{
    private readonly HttpClient _client;

    public LandingTests(InsuHubWebApplicationFactory factory)
    {
        _client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
        });
    }

    [Fact]
    public async Task LandingRendersPrimaryCallToAction()
    {
        var response = await _client.GetAsync("/");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("شروع استعلام", html, StringComparison.Ordinal);
        Assert.Contains("InsuHub", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task StartWithoutBrokerRedirectsToDefaultTenant()
    {
        var response = await _client.GetAsync("/start");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("http://demo-broker.localhost/", response.Headers.Location?.ToString());
    }

    [Fact]
    public async Task StartWithBrokerRedirectsToThatTenant()
    {
        var response = await _client.GetAsync("/start?broker=alborz");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("http://alborz.localhost/", response.Headers.Location?.ToString());
    }

    [Fact]
    public async Task StartWithUnknownBrokerFallsBackWithNotice()
    {
        var response = await _client.GetAsync("/start?broker=does-not-exist");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(
            "http://demo-broker.localhost/?notice=broker_not_found",
            response.Headers.Location?.ToString());
    }

    [Fact]
    public async Task StartWithSuspendedTenantReturnsMessagePage()
    {
        var response = await _client.GetAsync("/start?broker=suspended-broker");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("غیرفعال", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PublicTenantEndpointReturnsBranding()
    {
        var response = await _client.GetAsync("/api/v1/public/tenant?code=alborz");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("alborz", json.RootElement.GetProperty("code").GetString());
        Assert.Equal("کارگزاری البرز", json.RootElement.GetProperty("displayName").GetString());
    }

    [Fact]
    public async Task HealthEndpointIsOk()
    {
        var response = await _client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}

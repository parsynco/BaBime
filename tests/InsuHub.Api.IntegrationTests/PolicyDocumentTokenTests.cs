using InsuHub.Application.Policies;
using InsuHub.Infrastructure.Policies;
using Microsoft.Extensions.DependencyInjection;

namespace InsuHub.Api.IntegrationTests;

/// <summary> (FR-POL-003):.</summary>
public sealed class PolicyDocumentTokenTests
{
    [Fact]
    public void TokenExpiresAfterConfiguredLifetime()
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 6, 1, 10, 0, 0, TimeSpan.Zero));
        var service = new HmacDocumentTokenService(Options(TimeSpan.FromMinutes(15)), time);
        var policyId = Guid.NewGuid();

        var token = service.Issue(policyId);
        Assert.True(service.Validate(policyId, token));

        time.Advance(TimeSpan.FromMinutes(14));
        Assert.True(service.Validate(policyId, token));

        time.Advance(TimeSpan.FromMinutes(2));
        Assert.False(service.Validate(policyId, token));
    }

    [Fact]
    public void TokenIsBoundToPolicyAndSignature()
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 6, 1, 10, 0, 0, TimeSpan.Zero));
        var service = new HmacDocumentTokenService(Options(TimeSpan.FromMinutes(15)), time);
        var policyId = Guid.NewGuid();
        var token = service.Issue(policyId);

        Assert.False(service.Validate(Guid.NewGuid(), token));
        Assert.False(service.Validate(policyId, token[..^2] + "xy"));
        Assert.False(service.Validate(policyId, "not-a-token"));
        Assert.False(service.Validate(policyId, string.Empty));
        Assert.False(service.Validate(policyId, $"{long.MaxValue}.forged"));
    }

    [Fact]
    public void PreviousKeyValidatesLinksIssuedBeforeRotation()
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 6, 1, 10, 0, 0, TimeSpan.Zero));
        var policyId = Guid.NewGuid();
        var oldKey = new string('a', 32);
        var newKey = new string('b', 32);
        var before = new HmacDocumentTokenService(
            Options(TimeSpan.FromMinutes(15), oldKey, keyId: "v1"), time);
        var token = before.Issue(policyId);

        var after = new HmacDocumentTokenService(
            Options(TimeSpan.FromMinutes(15), newKey, keyId: "v2", previous: $"v1:{oldKey}"), time);
        Assert.True(after.Validate(policyId, token));
        Assert.StartsWith("v2.", after.Issue(policyId), StringComparison.Ordinal);

        var withoutPrevious = new HmacDocumentTokenService(
            Options(TimeSpan.FromMinutes(15), newKey, keyId: "v2"), time);
        Assert.False(withoutPrevious.Validate(policyId, token));
    }

    [Fact]
    public async Task DocumentEndpointReturnsNotFoundForUnknownPolicyWithValidSignature()
    {
        using var factory = new InsuHubWebApplicationFactory();
        using var client = factory.CreateClient();
        var tokens = factory.Services.GetRequiredService<IDocumentTokenService>();
        var policyId = Guid.NewGuid();
        var token = tokens.Issue(policyId);

        var response = await client.GetAsync(
            $"/api/v1/policies/{policyId}/document?token={Uri.EscapeDataString(token)}");
        Assert.Equal(System.Net.HttpStatusCode.NotFound, response.StatusCode);

        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("POLICY_DOCUMENT_NOT_FOUND", body, StringComparison.Ordinal);
    }

    private static PolicyOptions Options(
        TimeSpan lifetime,
        string key = "test-document-token-key",
        string keyId = "v1",
        string? previous = null) => new()
        {
            DocumentTokenLifetimeSeconds = (int)lifetime.TotalSeconds,
            DocumentTokenKey = key,
            DocumentTokenKeyId = keyId,
            DocumentTokenPreviousKeys = previous,
        };

    private sealed class FakeTimeProvider(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset _now = start;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan delta) => _now += delta;
    }
}

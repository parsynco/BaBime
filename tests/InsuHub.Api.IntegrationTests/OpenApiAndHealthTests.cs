using System.Net;

namespace InsuHub.Api.IntegrationTests;

public sealed class OpenApiAndHealthTests
{
    [Fact]
    public async Task SwaggerDocumentIsAvailable()
    {
        using var factory = new InsuHubWebApplicationFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/swagger/v1/swagger.json");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("\"openapi\"", body, StringComparison.Ordinal);
        Assert.Contains("/api/v1/", body, StringComparison.Ordinal);
    }
}

namespace InsuHub.Core.Client;

/// <summary>Configuration for module hosts that consume Core over HTTP.</summary>
public sealed class CoreApiOptions
{
    public const string SectionName = "CoreApi";
    /// <summary>Base URL of the Core service (authoritative data source).</summary>
    public string BaseUrl { get; set; } = "http://localhost:5000";
    /// <summary>Optional service-to-service key sent as X-Core-Key.</summary>
    public string? ApiKey { get; set; }
}

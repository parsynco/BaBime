namespace InsuHub.Application.Platform;

/// <summary>
/// Platform-level settings (not tenant). Read from <c>Platform</c> section in appsettings.
/// </summary>
public sealed class PlatformOptions
{
    public const string SectionName = "Platform";

    /// <summary>Base platform domain; each tenant subdomain is built from it.</summary>
    public string BaseDomain { get; set; } = "insuhub.ir";

    /// <summary>Default tenant when link opens without <c>?broker=</c> opens.</summary>
    public string DefaultTenantCode { get; set; } = "demo-broker";

    /// <summary>
    /// When true, this host runs as a self-contained tenant instance (own VPS):
    /// it bootstraps a default tenant + tenant admin on first run and does not
    /// require the central SuperAdmin to operate.
    /// </summary>
    public bool Standalone { get; set; }

    /// <summary>
    /// Shared secret used by the central SuperAdmin (on insuhub.ir) to call the
    /// remote management API of this tenant instance. Empty disables remote management.
    /// </summary>
    public string ManagementApiKey { get; set; } = string.Empty;

    /// <summary>
    /// Expert/broker login URL. In development <c>/issuer/</c> and in production panel domain.
    /// </summary>
    public string IssuerUrl { get; set; } = "/issuer/";
}

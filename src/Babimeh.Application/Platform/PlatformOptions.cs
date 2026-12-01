namespace Babimeh.Application.Platform;

/// <summary>
/// Platform-level settings (not tenant). Read from <c>Platform</c> section in appsettings.
/// </summary>
public sealed class PlatformOptions
{
    public const string SectionName = "Platform";

    /// <summary>Base platform domain; each tenant subdomain is built from it.</summary>
    public string BaseDomain { get; set; } = "babimeh.ir";

    /// <summary>Default tenant when link opens without <c>?broker=</c> opens.</summary>
    public string DefaultTenantCode { get; set; } = "demo-broker";

    /// <summary>
    /// Expert/broker login URL. In development <c>/issuer/</c> and in production panel domain.
    /// </summary>
    public string IssuerUrl { get; set; } = "/issuer/";
}

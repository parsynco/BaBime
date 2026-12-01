namespace Babimeh.Infrastructure.Tenancy;

/// <summary>
/// tenant connection string (/). <c>Platform</c> appsettings.
/// </summary>
public sealed class TenantSeedOptions
{
    public const string SectionName = "Platform";

    public List<TenantSeed> Tenants { get; set; } = [];
}

public sealed class TenantSeed
{
    public string Code { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public string Status { get; set; } = "active";

    public string PrimaryColor { get; set; } = "#0F6F5C";

    public string SecondaryColor { get; set; } = "#F2B544";

    public string? LogoUrl { get; set; }

    public string? SupportPhone { get; set; }

    public string? CustomDomain { get; set; }
}

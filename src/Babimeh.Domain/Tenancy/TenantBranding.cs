namespace Babimeh.Domain.Tenancy;

/// <summary>
///..
/// </summary>
public sealed record TenantBranding
{
    public required string DisplayName { get; init; }

    public required string PrimaryColor { get; init; }

    public required string SecondaryColor { get; init; }

    public string? LogoUrl { get; init; }

    public string? SupportPhone { get; init; }
}

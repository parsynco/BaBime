namespace Babimeh.Web.Hosting;

/// <summary>
/// tenant SPA.
/// </summary>
public sealed record TenantBrandingResponse(
    string Code,
    string DisplayName,
    string? LogoUrl,
    string PrimaryColor,
    string SecondaryColor,
    string? SupportPhone);

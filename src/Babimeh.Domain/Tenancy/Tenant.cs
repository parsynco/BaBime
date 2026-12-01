namespace Babimeh.Domain.Tenancy;

/// <summary>
///. tenant URL.
/// </summary>
public sealed class Tenant
{
    public required string Code { get; init; }

    public required TenantBranding Branding { get; set; }

    public TenantStatus Status { get; set; } = TenantStatus.Active;

    /// <summary>
    /// MVP.
    /// </summary>
    public string? CustomDomain { get; set; }

    public bool IsActive => Status is TenantStatus.Active or TenantStatus.Trial;

    public static string NormalizeCode(string? code) =>
        (code ?? string.Empty).Trim().ToLowerInvariant();
}

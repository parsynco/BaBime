namespace InsuHub.Domain.Tenancy;

/// <summary>
/// One config value for one tenant. Values are stored as JSON.
/// The allowed keys and their types come from <see cref="ConfigKeySchema"/>.
/// </summary>
public sealed class TenantConfig
{
    public required string TenantCode { get; init; }

    public required string Key { get; init; }

    public required string ValueJson { get; set; }

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public string? UpdatedBy { get; set; }
}
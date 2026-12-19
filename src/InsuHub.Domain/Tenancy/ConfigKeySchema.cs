namespace InsuHub.Domain.Tenancy;

/// <summary>
/// System-owned definition of one config key. It is not tenant-specific.
/// It says what type the value must have and what the default value is.
/// </summary>
public sealed class ConfigKeySchema
{
    public required string Key { get; init; }

    /// <summary>One of: int, bool, string, json.</summary>
    public required string ValueType { get; init; }

    /// <summary>JSON with limits, e.g. {"min":1,"max":10} or {"allowed":["a","b"]}.</summary>
    public string? ConstraintsJson { get; init; }

    /// <summary>JSON default value.</summary>
    public required string DefaultValueJson { get; init; }
}
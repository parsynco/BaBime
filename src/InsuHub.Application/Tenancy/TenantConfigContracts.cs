using InsuHub.Domain.Tenancy;
using System.Text.Json;

namespace InsuHub.Application.Tenancy;

public interface ITenantConfigService
{
    Task<IReadOnlyList<ConfigKeySchema>> ListSchemaAsync(CancellationToken cancellationToken = default);

    Task<ConfigKeySchema?> FindSchemaAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>Returns the stored value or the schema default value as JSON.</summary>
    Task<string> GetValueJsonAsync(string tenantCode, string key, CancellationToken cancellationToken = default);

    /// <summary>Returns the stored row, if any.</summary>
    Task<TenantConfig?> FindAsync(string tenantCode, string key, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<TenantConfig>> ListAsync(string tenantCode, CancellationToken cancellationToken = default);

    /// <summary>Validates against schema and upserts. Throws ArgumentException on unknown/bad value.</summary>
    Task SetAsync(string tenantCode, string key, string valueJson, string? updatedBy = null, CancellationToken cancellationToken = default);
}

public static class TenantConfigValueValidator
{
    public static void Validate(ConfigKeySchema schema, string valueJson)
    {
        ArgumentNullException.ThrowIfNull(schema);
        if (string.IsNullOrWhiteSpace(valueJson))
        {
            throw new ArgumentException("Value is required.", nameof(valueJson));
        }

        using var doc = JsonDocument.Parse(valueJson);
        var root = doc.RootElement;

        switch (schema.ValueType)
        {
            case "int":
                if (root.ValueKind != JsonValueKind.Number || !root.TryGetInt32(out var number))
                {
                    throw new ArgumentException($"Value for '{schema.Key}' must be an integer.");
                }
                ApplyIntConstraints(schema, number);
                break;
            case "bool":
                if (root.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                {
                    throw new ArgumentException($"Value for '{schema.Key}' must be true or false.");
                }
                break;
            case "string":
                if (root.ValueKind != JsonValueKind.String)
                {
                    throw new ArgumentException($"Value for '{schema.Key}' must be a string.");
                }
                ApplyStringConstraints(schema, root.GetString()!);
                break;
            case "json":
                // any valid JSON accepted
                break;
            default:
                throw new InvalidOperationException($"Unknown value type '{schema.ValueType}'.");
        }
    }

    private static void ApplyIntConstraints(ConfigKeySchema schema, int value)
    {
        if (string.IsNullOrWhiteSpace(schema.ConstraintsJson)) return;
        using var doc = JsonDocument.Parse(schema.ConstraintsJson);
        var root = doc.RootElement;
        if (root.TryGetProperty("min", out var min) && value < min.GetInt32())
        {
            throw new ArgumentException($"Value for key must be at least {min.GetInt32()}.");
        }
        if (root.TryGetProperty("max", out var max) && value > max.GetInt32())
        {
            throw new ArgumentException($"Value for key must be at most {max.GetInt32()}.");
        }
    }

    private static void ApplyStringConstraints(ConfigKeySchema schema, string value)
    {
        if (string.IsNullOrWhiteSpace(schema.ConstraintsJson)) return;
        using var doc = JsonDocument.Parse(schema.ConstraintsJson);
        var root = doc.RootElement;
        if (root.TryGetProperty("allowed", out var allowed) && allowed.ValueKind == JsonValueKind.Array)
        {
            var ok = false;
            foreach (var item in allowed.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String && string.Equals(item.GetString(), value, StringComparison.Ordinal))
                {
                    ok = true;
                    break;
                }
            }
            if (!ok)
            {
                throw new ArgumentException($"Value for key is not in the allowed list.");
            }
        }
    }
}
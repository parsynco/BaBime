using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using InsuHub.Application.Platform;
using InsuHub.Infrastructure.Persistence;

namespace InsuHub.Infrastructure.Platform;

/// <summary>Durable tenant export store backed by business_records (FR-ADM-012).</summary>
public sealed class EfTenantExportStore(IAggregateRepository repository) : ITenantExportStore
{
    public async Task SaveAsync(TenantExport value, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(value);
        await repository.UpsertAsync(ToRecord(value), cancellationToken).ConfigureAwait(false);
    }

    public async Task<TenantExport?> FindAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var record = await repository
            .FindAnyTenantAsync(AggregateRecordTypes.TenantExport, id, cancellationToken)
            .ConfigureAwait(false);
        return record is null ? null : ToModel(record);
    }

    private static AggregateRecord ToRecord(TenantExport value) => new()
    {
        TenantCode = value.TenantCode,
        RecordType = AggregateRecordTypes.TenantExport,
        RecordId = value.Id,
        Status = "ready",
        Scope = "export",
        NaturalKey = value.Id.ToString("N"),
        CreatedAt = value.CreatedAt,
        UpdatedAt = value.CreatedAt,
        Payload = JsonSerializer.Serialize(new TenantExportState
        {
            Id = value.Id,
            TenantCode = value.TenantCode,
            FileName = value.FileName,
            ContentBase64 = Convert.ToBase64String(value.Content),
            CreatedAt = value.CreatedAt,
            ExpiresAt = value.ExpiresAt,
            CreatedBy = value.CreatedBy,
        }),
    };

    private static TenantExport ToModel(AggregateRecord record)
    {
        var state = JsonSerializer.Deserialize<TenantExportState>(record.Payload)
            ?? throw new InvalidOperationException("Stored tenant export payload is invalid.");
        return new TenantExport(
            state.Id,
            state.TenantCode,
            state.FileName,
            Convert.FromBase64String(state.ContentBase64),
            state.CreatedAt,
            state.ExpiresAt,
            state.CreatedBy);
    }

    private sealed class TenantExportState
    {
        public Guid Id { get; set; }

        public string TenantCode { get; set; } = string.Empty;

        public string FileName { get; set; } = string.Empty;

        public string ContentBase64 { get; set; } = string.Empty;

        public DateTimeOffset CreatedAt { get; set; }

        public DateTimeOffset ExpiresAt { get; set; }

        public string? CreatedBy { get; set; }
    }
}

/// <summary>In-memory tenant export store for non-durable hosts (FR-ADM-012).</summary>
public sealed class InMemoryTenantExportStore : ITenantExportStore
{
    private readonly ConcurrentDictionary<Guid, TenantExport> _exports = new();

    public Task SaveAsync(TenantExport value, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(value);
        _exports[value.Id] = value;
        return Task.CompletedTask;
    }

    public Task<TenantExport?> FindAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_exports.GetValueOrDefault(id));
}

/// <summary>
/// FR-ADM-012: short-lived signed export links. The token is HMAC-SHA256 over export id,
/// tenant code and expiry, keyed with the policy document token key (same secret store).
/// </summary>
public sealed class TenantExportLinkService : ITenantExportLinkService
{
    private readonly InsuHub.Application.Policies.PolicyOptions _options;
    private readonly TimeProvider _timeProvider;

    public TenantExportLinkService(
        InsuHub.Application.Policies.PolicyOptions options,
        TimeProvider timeProvider)
    {
        _options = options;
        _timeProvider = timeProvider;
    }

    public string Issue(Guid exportId, string tenantCode)
    {
        var code = (tenantCode ?? string.Empty).Trim().ToLowerInvariant();
        var expires = _timeProvider.GetUtcNow().AddMinutes(15).ToUnixTimeSeconds();
        return $"{_options.DocumentTokenKeyId}.{expires.ToString(CultureInfo.InvariantCulture)}.{Sign(code, exportId, expires)}";
    }

    public string BuildPath(Guid exportId, string tenantCode)
    {
        var code = (tenantCode ?? string.Empty).Trim().ToLowerInvariant();
        return $"/api/v1/admin/maintenance/export-download/{exportId:N}?tenantCode={Uri.EscapeDataString(code)}&token={Uri.EscapeDataString(Issue(exportId, code))}";
    }

    public bool TryValidate(Guid exportId, string tenantCode, string token)
    {
        if (string.IsNullOrWhiteSpace(tenantCode) || string.IsNullOrWhiteSpace(token))
        {
            return false;
        }

        var parts = token.Split('.');
        if (parts.Length != 3)
        {
            return false;
        }

        if (!long.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var expires))
        {
            return false;
        }

        string key;
        if (string.Equals(parts[0], _options.DocumentTokenKeyId, StringComparison.Ordinal))
        {
            key = _options.DocumentTokenKey;
        }
        else if (_options.PreviousDocumentTokenKeys().TryGetValue(parts[0], out var previousKey))
        {
            key = previousKey;
        }
        else
        {
            return false;
        }

        if (expires < _timeProvider.GetUtcNow().ToUnixTimeSeconds())
        {
            return false;
        }

        var code = tenantCode.Trim().ToLowerInvariant();
        var expected = SignWith(key, parts[0], code, exportId, expires);
        var provided = Encoding.ASCII.GetBytes(parts[2]);
        var expectedBytes = Encoding.ASCII.GetBytes(expected);
        return expectedBytes.Length == provided.Length
            && CryptographicOperations.FixedTimeEquals(expectedBytes, provided);
    }

    private string Sign(string tenantCode, Guid exportId, long expires) =>
        SignWith(_options.DocumentTokenKey, _options.DocumentTokenKeyId, tenantCode, exportId, expires);

    private static string SignWith(string key, string keyId, string tenantCode, Guid exportId, long expires)
    {
        var payload = Encoding.UTF8.GetBytes(
            $"export|{keyId}|{tenantCode}|{exportId:N}|{expires.ToString(CultureInfo.InvariantCulture)}");
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(key));
        return Convert.ToBase64String(hmac.ComputeHash(payload))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }
}

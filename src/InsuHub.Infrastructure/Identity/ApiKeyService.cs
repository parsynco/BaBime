using System.Security.Cryptography;
using System.Text;
using InsuHub.Application.Identity;

namespace InsuHub.Infrastructure.Identity;

public sealed class ApiKeyService(IApiKeyStore store, TimeProvider timeProvider) : IApiKeyService
{
    private const string PrefixMarker = "bk_";

    public async Task<(ApiKey Key, string PlainText)> CreateAsync(
        string tenantCode,
        string name,
        string[] scopes,
        DateTimeOffset? expiresAt,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var raw = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
        var plainText = $"{PrefixMarker}{raw}";
        var prefix = plainText[..12];
        var key = new ApiKey(
            Guid.NewGuid(),
            tenantCode.Trim().ToLowerInvariant(),
            name.Trim(),
            prefix,
            Hash(plainText),
            scopes ?? [],
            true,
            timeProvider.GetUtcNow(),
            expiresAt,
            null,
            null);

        await store.IssueAsync(key, cancellationToken).ConfigureAwait(false);
        return (key, plainText);
    }

    public Task<IReadOnlyList<ApiKey>> ListAsync(string tenantCode, CancellationToken cancellationToken = default) =>
        store.ListForTenantAsync(tenantCode, cancellationToken);

    public Task<ApiKey?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        store.FindByIdAsync(id, cancellationToken);

    public Task RevokeAsync(Guid id, CancellationToken cancellationToken = default) =>
        store.RevokeAsync(id, cancellationToken);

    public async Task<bool> ValidateAsync(string plainTextKey, string scope, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(plainTextKey) || plainTextKey.Length < 12)
        {
            return false;
        }

        var prefix = plainTextKey[..12];
        var key = await store.FindByPrefixAsync(prefix, cancellationToken).ConfigureAwait(false);
        if (key is null || !key.Active)
        {
            return false;
        }

        if (key.ExpiresAt is not null && key.ExpiresAt < timeProvider.GetUtcNow())
        {
            return false;
        }

        if (!string.Equals(key.KeyHash, Hash(plainTextKey), StringComparison.Ordinal))
        {
            return false;
        }

        if (!string.IsNullOrEmpty(scope) && !key.Scopes.Contains(scope, StringComparer.Ordinal))
        {
            return false;
        }

        return true;
    }

    private static string Hash(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();
}

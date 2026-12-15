namespace InsuHub.Application.Identity;

public sealed record ApiKey(
    Guid Id,
    string TenantCode,
    string Name,
    string KeyPrefix,
    string KeyHash,
    string[] Scopes,
    bool Active,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ExpiresAt,
    DateTimeOffset? LastUsedAt,
    DateTimeOffset? RevokedAt);

public interface IApiKeyStore
{
    Task<IReadOnlyList<ApiKey>> ListForTenantAsync(string tenantCode, CancellationToken cancellationToken = default);
    Task<ApiKey?> FindByPrefixAsync(string prefix, CancellationToken cancellationToken = default);
    Task<ApiKey?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task IssueAsync(ApiKey key, CancellationToken cancellationToken = default);
    Task RevokeAsync(Guid id, CancellationToken cancellationToken = default);
}

public interface IApiKeyService
{
    Task<(ApiKey Key, string PlainText)> CreateAsync(
        string tenantCode,
        string name,
        string[] scopes,
        DateTimeOffset? expiresAt,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ApiKey>> ListAsync(string tenantCode, CancellationToken cancellationToken = default);

    Task<ApiKey?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task RevokeAsync(Guid id, CancellationToken cancellationToken = default);

    Task<bool> ValidateAsync(string plainTextKey, string scope, CancellationToken cancellationToken = default);

    /// <summary>Resolves a valid plain-text key (prefix, hash, active, expiry and scope) or null.</summary>
    Task<ApiKey?> ResolveAsync(string plainTextKey, string scope, CancellationToken cancellationToken = default);
}

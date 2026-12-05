namespace InsuHub.Application.Tenancy;

/// <summary>
/// Custom tenant domain ownership verification (FR-TNT-004).
/// A tenant publishes a one-time text token at <c>/.well-known/insuhub-domain.txt</c>; the service
/// verifies it over HTTP before the host is allowed to resolve to the tenant SPA.
/// </summary>
public interface ITenantDomainService
{
    Task<TenantDomainStatus?> GetAsync(string tenantCode, CancellationToken cancellationToken = default);

    Task<TenantDomainStatus> StartAsync(
        string tenantCode,
        string host,
        CancellationToken cancellationToken = default);

    Task<TenantDomainResult> VerifyAsync(string tenantCode, CancellationToken cancellationToken = default);

    Task RemoveAsync(string tenantCode, CancellationToken cancellationToken = default);

    Task<string?> ResolveTenantAsync(string host, CancellationToken cancellationToken = default);
}

public sealed record TenantDomainStatus(
    string Host,
    string TenantCode,
    string VerificationToken,
    DateTimeOffset CreatedAt,
    DateTimeOffset? VerifiedAt)
{
    public bool IsVerified => VerifiedAt is not null;
}

public sealed record TenantDomainResult(bool Succeeded, string? ErrorCode, string? ErrorMessage)
{
    public static TenantDomainResult Ok() => new(true, null, null);

    public static TenantDomainResult Fail(string code, string message) => new(false, code, message);
}

public static class TenantDomainRules
{
    public const string VerificationPath = "/.well-known/insuhub-domain.txt";

    public static string? NormalizeHost(string? value)
    {
        var host = (value ?? string.Empty).Trim().ToLowerInvariant();
        if (host.StartsWith("https://", StringComparison.Ordinal))
        {
            host = host[8..];
        }
        else if (host.StartsWith("http://", StringComparison.Ordinal))
        {
            host = host[7..];
        }

        var slash = host.IndexOf('/', StringComparison.Ordinal);
        if (slash >= 0)
        {
            host = host[..slash];
        }

        if (host.Length is < 4 or > 253
            || host.Contains(':', StringComparison.Ordinal)
            || host.StartsWith("www.", StringComparison.Ordinal)
            || !host.Contains('.', StringComparison.Ordinal)
            || host.Split('.').Any(label => label.Length is 0 or > 63))
        {
            return null;
        }

        return host.All(character =>
            char.IsAsciiLetterOrDigit(character) || character is '-' or '.')
            ? host
            : null;
    }
}

namespace Babimeh.Application.Consent;

/// <summary>Append-only customer consent trail (NFR-COMP-002).</summary>
public interface ICustomerConsentService
{
    Task<IReadOnlyList<CustomerConsent>> ListAsync(
        string tenantCode,
        Guid customerId,
        CancellationToken cancellationToken = default);

    Task<CustomerConsent> RecordAsync(
        string tenantCode,
        Guid customerId,
        string kind,
        string version,
        string? ipAddress,
        string? userAgent,
        CancellationToken cancellationToken = default);
}

public sealed record CustomerConsent(
    Guid Id,
    string Kind,
    string Version,
    DateTimeOffset AcceptedAt,
    string? IpAddress,
    string? UserAgent);

public static class ConsentKinds
{
    public const string Terms = "terms";
    public const string Privacy = "privacy";
    public const string Marketing = "marketing";

    public static readonly string[] All = [Terms, Privacy, Marketing];

    public static bool IsKnown(string kind) =>
        All.Contains(kind, StringComparer.Ordinal);
}

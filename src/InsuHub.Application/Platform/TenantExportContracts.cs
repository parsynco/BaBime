namespace InsuHub.Application.Platform;

/// <summary>
/// FR-ADM-012: a prepared tenant export file. Content is the encrypted payload;
/// the signed link is valid until ExpiresAt.
/// </summary>
public sealed record TenantExport(
    Guid Id,
    string TenantCode,
    string FileName,
    byte[] Content,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    string? CreatedBy);

public interface ITenantExportStore
{
    Task SaveAsync(TenantExport value, CancellationToken cancellationToken = default);

    Task<TenantExport?> FindAsync(Guid id, CancellationToken cancellationToken = default);
}

/// <summary>
/// FR-ADM-012: issues and validates short-lived signed download links for tenant exports.
/// </summary>
public interface ITenantExportLinkService
{
    string Issue(Guid exportId, string tenantCode);

    string BuildPath(Guid exportId, string tenantCode);

    bool TryValidate(Guid exportId, string tenantCode, string token);
}

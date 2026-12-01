namespace Babimeh.Application.Auditing;

public sealed record AuditEntry(
    string Action,
    string Summary,
    string? TenantCode = null,
    Guid? ActorId = null,
    string? ActorEmail = null,
    string? EntityType = null,
    string? EntityId = null,
    string? IpAddress = null);

public sealed record AuditRecord(
    long Id,
    string? TenantCode,
    Guid? ActorId,
    string? ActorEmail,
    string Action,
    string? EntityType,
    string? EntityId,
    string Summary,
    string? IpAddress,
    DateTimeOffset CreatedAt);

/// <summary>
/// Audit report filter (FR-TNT-006 FR-ADM-008): ()
/// tenant. tenant
///.
/// </summary>
public sealed record AuditQuery(
    string? ActorEmail = null,
    string? Action = null,
    string? TenantCode = null,
    DateTimeOffset? From = null,
    DateTimeOffset? To = null,
    int Take = 100);

public interface IAuditLog
{
    Task RecordAsync(AuditEntry entry, CancellationToken cancellationToken = default);

    /// <summary>Most recent records visible in current tenant context.</summary>
    Task<IReadOnlyList<AuditRecord>> RecentAsync(
        int take = 50,
        CancellationToken cancellationToken = default);

    /// <summary>Search visible records with user/action filters (FR-TNT-006).</summary>
    Task<IReadOnlyList<AuditRecord>> SearchAsync(
        AuditQuery query,
        CancellationToken cancellationToken = default);
}

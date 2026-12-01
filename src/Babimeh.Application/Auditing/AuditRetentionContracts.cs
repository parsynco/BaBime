namespace Babimeh.Application.Auditing;

/// <summary>
/// Append-only audit retention (NFR-SEC-013 / §6.5). Only the retention job may purge rows,
/// and only those older than the configured retention window.
/// </summary>
public interface IAuditRetention
{
    /// <summary>Deletes audit rows created before <paramref name="cutoff"/> and returns the count.</summary>
    Task<int> PurgeBeforeAsync(DateTimeOffset cutoff, CancellationToken cancellationToken = default);

    /// <summary>Returns the count of rows older than <paramref name="cutoff"/> without deleting them.</summary>
    Task<int> CountBeforeAsync(DateTimeOffset cutoff, CancellationToken cancellationToken = default);
}

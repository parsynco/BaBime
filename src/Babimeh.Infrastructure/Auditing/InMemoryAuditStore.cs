using Babimeh.Application.Auditing;

namespace Babimeh.Infrastructure.Auditing;

/// <summary>
///. audit scoped
///.
/// </summary>
public sealed class InMemoryAuditStore
{
    private readonly object _gate = new();
    private readonly List<AuditRecord> _records = [];
    private long _lastId;

    public AuditRecord Add(AuditEntry entry)
    {
        lock (_gate)
        {
            var record = new AuditRecord(
                ++_lastId,
                entry.TenantCode,
                entry.ActorId,
                entry.ActorEmail,
                entry.Action,
                entry.EntityType,
                entry.EntityId,
                entry.Summary,
                entry.IpAddress,
                DateTimeOffset.UtcNow);

            _records.Add(record);
            return record;
        }
    }

    public IReadOnlyList<AuditRecord> Snapshot()
    {
        lock (_gate)
        {
            return _records.ToArray();
        }
    }

    public int PurgeBefore(DateTimeOffset cutoff)
    {
        lock (_gate)
        {
            var before = _records.Where(r => r.CreatedAt < cutoff).ToList();
            foreach (var record in before)
            {
                _records.Remove(record);
            }
            return before.Count;
        }
    }
}

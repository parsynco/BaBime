using InsuHub.Application.Auditing;
using InsuHub.Application.Common;

namespace InsuHub.Infrastructure.Auditing;

public sealed class InMemoryAuditLog : IAuditLog
{
    private readonly InMemoryAuditStore _store;
    private readonly ITenantContext _tenantContext;

    public InMemoryAuditLog(InMemoryAuditStore store, ITenantContext tenantContext)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(tenantContext);

        _store = store;
        _tenantContext = tenantContext;
    }

    public Task RecordAsync(AuditEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        _store.Add(entry);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<AuditRecord>> RecentAsync(
        int take = 50,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<AuditRecord>>(Order(Visible(), take));

    public Task<IReadOnlyList<AuditRecord>> SearchAsync(
        AuditQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        IEnumerable<AuditRecord> records = Visible();

        var actor = (query.ActorEmail ?? string.Empty).Trim();
        if (actor.Length > 0)
        {
            records = records.Where(record =>
                record.ActorEmail is not null
                && record.ActorEmail.Contains(actor, StringComparison.OrdinalIgnoreCase));
        }

        var action = (query.Action ?? string.Empty).Trim();
        if (action.Length > 0)
        {
            records = records.Where(record =>
                string.Equals(record.Action, action, StringComparison.OrdinalIgnoreCase));
        }

        // tenant Platform admin.
        var tenant = (query.TenantCode ?? string.Empty).Trim().ToLowerInvariant();
        if (tenant.Length > 0 && _tenantContext.IsPlatformAdmin)
        {
            records = records.Where(record =>
                string.Equals(record.TenantCode, tenant, StringComparison.Ordinal));
        }

        if (query.From is { } from)
        {
            records = records.Where(record => record.CreatedAt >= from);
        }

        if (query.To is { } to)
        {
            records = records.Where(record => record.CreatedAt <= to);
        }

        return Task.FromResult<IReadOnlyList<AuditRecord>>(Order(records, query.Take));
    }

    private AuditRecord[] Visible() =>
        _tenantContext.IsPlatformAdmin
            ? _store.Snapshot().ToArray()
            : _tenantContext.TenantCode is { Length: > 0 } code
                ? _store.Snapshot().Where(record => record.TenantCode == code).ToArray()
                : [];

    private static AuditRecord[] Order(IEnumerable<AuditRecord> records, int take) =>
        records
            .OrderByDescending(record => record.CreatedAt)
            .ThenByDescending(record => record.Id)
            .Take(Math.Clamp(take, 1, 500))
            .ToArray();
}

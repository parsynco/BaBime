using Babimeh.Application.Auditing;
using Babimeh.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Babimeh.Infrastructure.Auditing;

public sealed class EfAuditRetention(IDbContextFactory<BabimehDbContext> contextFactory) : IAuditRetention
{
    public async Task<int> PurgeBeforeAsync(DateTimeOffset cutoff, CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await context.AuditLogs
            .Where(log => log.CreatedAt < cutoff)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<int> CountBeforeAsync(DateTimeOffset cutoff, CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await context.AuditLogs
            .AsNoTracking()
            .CountAsync(log => log.CreatedAt < cutoff, cancellationToken)
            .ConfigureAwait(false);
    }
}

public sealed class InMemoryAuditRetention(InMemoryAuditStore store) : IAuditRetention
{
    public Task<int> PurgeBeforeAsync(DateTimeOffset cutoff, CancellationToken cancellationToken = default)
    {
        int removed = 0;
        // InMemoryAuditStore does not expose delete; we count only.
        // For the in-memory host this is a no-op to keep audit append-only.
        return Task.FromResult(removed);
    }

    public Task<int> CountBeforeAsync(DateTimeOffset cutoff, CancellationToken cancellationToken = default)
    {
        int count = store.Snapshot().Count(r => r.CreatedAt < cutoff);
        return Task.FromResult(count);
    }
}

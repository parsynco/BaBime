using Babimeh.Application.Auditing;
using Babimeh.Application.Common;
using Babimeh.Domain.Auditing;
using Babimeh.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Babimeh.Infrastructure.Auditing;

public sealed class EfAuditLog(
    IDbContextFactory<BabimehDbContext> contextFactory,
    ITenantContext tenantContext) : IAuditLog
{
    public async Task RecordAsync(
        AuditEntry entry,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);

        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        context.AuditLogs.Add(new AuditLog
        {
            TenantCode = entry.TenantCode,
            ActorId = entry.ActorId,
            ActorEmail = entry.ActorEmail,
            Action = entry.Action,
            EntityType = entry.EntityType,
            EntityId = entry.EntityId,
            Summary = entry.Summary,
            IpAddress = entry.IpAddress,
            CreatedAt = DateTimeOffset.UtcNow,
        });

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<AuditRecord>> RecentAsync(
        int take = 50,
        CancellationToken cancellationToken = default)
    {
        if (!tenantContext.IsPlatformAdmin && tenantContext.TenantCode is null)
        {
            return [];
        }

        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        var query = context.AuditLogs.AsNoTracking();
        if (!tenantContext.IsPlatformAdmin)
        {
            var tenantCode = tenantContext.TenantCode;
            query = query.Where(log => log.TenantCode == tenantCode);
        }

        // append-only Id
        // DateTimeOffset provider (PostgreSQL/SQLite).
        var logs = await query
            .OrderByDescending(log => log.Id)
            .Take(Math.Clamp(take, 1, 500))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return logs
            .Select(log => new AuditRecord(
                log.Id,
                log.TenantCode,
                log.ActorId,
                log.ActorEmail,
                log.Action,
                log.EntityType,
                log.EntityId,
                log.Summary,
                log.IpAddress,
                log.CreatedAt))
            .ToArray();
    }

    public async Task<IReadOnlyList<AuditRecord>> SearchAsync(
        AuditQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (!tenantContext.IsPlatformAdmin && tenantContext.TenantCode is null)
        {
            return [];
        }

        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        var logs = context.AuditLogs.AsNoTracking();
        if (!tenantContext.IsPlatformAdmin)
        {
            var tenantCode = tenantContext.TenantCode;
            logs = logs.Where(log => log.TenantCode == tenantCode);
        }

        var actor = (query.ActorEmail ?? string.Empty).Trim().ToLowerInvariant();
        if (actor.Length > 0)
        {
            // lowercase LIKE PostgreSQL
            //.
            var pattern = $"%{actor}%";
            logs = logs.Where(log =>
                log.ActorEmail != null && EF.Functions.Like(log.ActorEmail, pattern));
        }

        var action = (query.Action ?? string.Empty).Trim();
        if (action.Length > 0)
        {
            logs = logs.Where(log => log.Action == action);
        }

        // tenant Platform admin tenant.
        if (tenantContext.IsPlatformAdmin && !string.IsNullOrWhiteSpace(query.TenantCode))
        {
            var tenant = query.TenantCode.Trim().ToLowerInvariant();
            logs = logs.Where(log => log.TenantCode == tenant);
        }

        // DateTimeOffset SQLite
        // /. Id.
        var hasRange = query.From is not null || query.To is not null;
        var fetch = hasRange ? Math.Max(Math.Clamp(query.Take, 1, 500), 500) : Math.Clamp(query.Take, 1, 500);

        var rows = await logs
            .OrderByDescending(log => log.Id)
            .Take(fetch)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        IEnumerable<AuditLog> filtered = rows;
        if (query.From is { } from)
        {
            filtered = filtered.Where(log => log.CreatedAt >= from);
        }

        if (query.To is { } to)
        {
            filtered = filtered.Where(log => log.CreatedAt <= to);
        }

        var records = filtered
            .Take(Math.Clamp(query.Take, 1, 500))
            .ToArray();

        return records
            .Select(log => new AuditRecord(
                log.Id,
                log.TenantCode,
                log.ActorId,
                log.ActorEmail,
                log.Action,
                log.EntityType,
                log.EntityId,
                log.Summary,
                log.IpAddress,
                log.CreatedAt))
            .ToArray();
    }
}

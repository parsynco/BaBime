using InsuHub.Application.Orders;
using InsuHub.Domain.Orders;
using InsuHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuHub.Infrastructure.Orders;

public sealed class SupportPoolService(InsuHubDbContext db) : ISupportPoolService
{
    public async Task<SupportPool> EnsureDefaultPoolAsync(string tenantCode, CancellationToken cancellationToken = default)
    {
        tenantCode = tenantCode.Trim().ToLowerInvariant();
        var existing = await db.SupportPools.FirstOrDefaultAsync(p => p.TenantCode == tenantCode && p.IsDefault, cancellationToken).ConfigureAwait(false);
        if (existing is not null) return existing;

        var pool = new SupportPool
        {
            TenantCode = tenantCode,
            Name = "Default",
            IsDefault = true,
            RulesJson = "{}",
            Priority = 0,
        };
        db.SupportPools.Add(pool);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return pool;
    }

    public async Task<IReadOnlyList<SupportPool>> ListPoolsAsync(string tenantCode, CancellationToken cancellationToken = default)
    {
        tenantCode = tenantCode.Trim().ToLowerInvariant();
        await EnsureDefaultPoolAsync(tenantCode, cancellationToken).ConfigureAwait(false);
        return await db.SupportPools.AsNoTracking().Where(p => p.TenantCode == tenantCode).OrderBy(p => p.Priority).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<SupportPool> AddPoolAsync(string tenantCode, string name, bool isDefault, string? rulesJson, int priority, CancellationToken cancellationToken = default)
    {
        tenantCode = tenantCode.Trim().ToLowerInvariant();
        var pool = new SupportPool
        {
            TenantCode = tenantCode,
            Name = name,
            IsDefault = isDefault,
            RulesJson = rulesJson,
            Priority = priority,
        };
        db.SupportPools.Add(pool);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return pool;
    }

    public Task AddMemberAsync(Guid poolId, Guid supportUserId, CancellationToken cancellationToken = default)
    {
        db.PoolMembers.Add(new PoolMember { PoolId = poolId, SupportUserId = supportUserId });
        return db.SaveChangesAsync(cancellationToken);
    }

    public async Task RemoveMemberAsync(Guid poolId, Guid supportUserId, CancellationToken cancellationToken = default)
    {
        var member = await db.PoolMembers.FirstOrDefaultAsync(m => m.PoolId == poolId && m.SupportUserId == supportUserId, cancellationToken).ConfigureAwait(false);
        if (member is null) return;
        db.PoolMembers.Remove(member);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<Guid?> PickAssigneeAsync(string tenantCode, string? orderType, CancellationToken cancellationToken = default)
    {
        tenantCode = tenantCode.Trim().ToLowerInvariant();
        await EnsureDefaultPoolAsync(tenantCode, cancellationToken).ConfigureAwait(false);

        var pools = await db.SupportPools.AsNoTracking().Where(p => p.TenantCode == tenantCode).OrderBy(p => p.Priority).ToListAsync(cancellationToken).ConfigureAwait(false);

        SupportPool? chosen = null;
        foreach (var pool in pools)
        {
            if (pool.IsDefault)
            {
                chosen = pool;
                continue;
            }
            if (string.IsNullOrWhiteSpace(pool.RulesJson) || pool.RulesJson == "{}") continue;
            // simple match: if rules contain order_type and equals orderType
            if (!string.IsNullOrWhiteSpace(orderType) && pool.RulesJson.Contains(orderType, StringComparison.OrdinalIgnoreCase))
            {
                chosen = pool;
                break;
            }
        }
        if (chosen is null)
        {
            chosen = pools.FirstOrDefault(p => p.IsDefault) ?? pools.FirstOrDefault();
        }
        if (chosen is null) return null;

        var memberIds = await db.PoolMembers.AsNoTracking().Where(m => m.PoolId == chosen.Id).Select(m => m.SupportUserId).ToListAsync(cancellationToken).ConfigureAwait(false);
        if (memberIds.Count == 0) return null;

        // count open orders per member
        var openCounts = new Dictionary<Guid, int>();
        foreach (var mid in memberIds)
        {
            var count = await db.OrderTransitions.AsNoTracking().CountAsync(t => t.TenantCode == tenantCode && t.ByUserId == mid, cancellationToken).ConfigureAwait(false);
            openCounts[mid] = count;
        }

        // least queue, then round-robin by id
        var pick = memberIds.OrderBy(m => openCounts[m]).ThenBy(m => m).FirstOrDefault();
        return pick;
    }
}
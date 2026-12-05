using Microsoft.EntityFrameworkCore;

namespace InsuHub.Infrastructure.Persistence;

/// <summary>
/// Durable aggregate access. Every method is tenant-scoped unless the name explicitly says
/// <c>AllTenants</c>; those methods exist only for platform-wide background workers.
/// </summary>
public interface IAggregateRepository
{
    Task<AggregateRecord?> FindAsync(
        string tenantCode,
        string recordType,
        Guid recordId,
        CancellationToken cancellationToken = default);

    Task<AggregateRecord?> FindByNaturalKeyAsync(
        string tenantCode,
        string recordType,
        string? scope,
        string naturalKey,
        CancellationToken cancellationToken = default);

    Task<AggregateRecord?> FindAnyTenantAsync(
        string recordType,
        Guid recordId,
        CancellationToken cancellationToken = default);

    Task<AggregateRecord?> FindByLookupKeyAnyTenantAsync(
        string recordType,
        string lookupKey,
        CancellationToken cancellationToken = default);

    Task<AggregateRecord?> FindByLookupKeyAsync(
        string tenantCode,
        string recordType,
        string lookupKey,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AggregateRecord>> ListAsync(
        string tenantCode,
        string recordType,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AggregateRecord>> ListByParentAsync(
        string tenantCode,
        string recordType,
        Guid parentId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AggregateRecord>> ListByOwnerAsync(
        string tenantCode,
        string recordType,
        Guid ownerId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AggregateRecord>> ListByScopeAsync(
        string tenantCode,
        string recordType,
        string scope,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AggregateRecord>> ListByStatusesAsync(
        string tenantCode,
        string recordType,
        IReadOnlyCollection<string> statuses,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AggregateRecord>> ListAllTenantsAsync(
        string recordType,
        IReadOnlyCollection<string> statuses,
        DateTimeOffset dueBefore,
        CancellationToken cancellationToken = default);

    /// <summary>Platform-wide records older than the cutoff; retention workers only.</summary>
    Task<IReadOnlyList<AggregateRecord>> ListAllBeforeAsync(
        string recordType,
        DateTimeOffset createdAtBefore,
        int limit,
        CancellationToken cancellationToken = default);

    Task InsertAsync(AggregateRecord record, CancellationToken cancellationToken = default);

    Task<bool> TryInsertAsync(AggregateRecord record, CancellationToken cancellationToken = default);

    Task UpsertAsync(AggregateRecord record, CancellationToken cancellationToken = default);

    Task SaveAsync(AggregateRecord record, CancellationToken cancellationToken = default);

    Task DeleteAsync(
        string tenantCode,
        string recordType,
        Guid recordId,
        CancellationToken cancellationToken = default);

    /// <summary>Allocates the next value for a tenant counter, safe across instances.</summary>
    Task<long> NextSequenceAsync(
        string tenantCode,
        string name,
        CancellationToken cancellationToken = default);
}

public sealed class EfAggregateRepository(
    IDbContextFactory<InsuHubDbContext> contextFactory,
    TimeProvider timeProvider) : IAggregateRepository
{
    private const int SequenceAttempts = 8;

    public async Task<AggregateRecord?> FindAsync(
        string tenantCode,
        string recordType,
        Guid recordId,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await db.BusinessRecords
            .AsNoTracking()
            .FirstOrDefaultAsync(
                record => record.TenantCode == tenantCode
                    && record.RecordType == recordType
                    && record.RecordId == recordId,
                cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<AggregateRecord?> FindByNaturalKeyAsync(
        string tenantCode,
        string recordType,
        string? scope,
        string naturalKey,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(naturalKey);

        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await db.BusinessRecords
            .AsNoTracking()
            .FirstOrDefaultAsync(
                record => record.TenantCode == tenantCode
                    && record.RecordType == recordType
                    && record.Scope == scope
                    && record.NaturalKey == naturalKey,
                cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<AggregateRecord?> FindAnyTenantAsync(
        string recordType,
        Guid recordId,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await db.BusinessRecords
            .AsNoTracking()
            .FirstOrDefaultAsync(
                record => record.RecordType == recordType && record.RecordId == recordId,
                cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<AggregateRecord?> FindByLookupKeyAnyTenantAsync(
        string recordType,
        string lookupKey,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(lookupKey);

        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await db.BusinessRecords
            .AsNoTracking()
            .FirstOrDefaultAsync(
                record => record.RecordType == recordType && record.LookupKey == lookupKey,
                cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<AggregateRecord?> FindByLookupKeyAsync(
        string tenantCode,
        string recordType,
        string lookupKey,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(lookupKey);

        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await db.BusinessRecords
            .AsNoTracking()
            .FirstOrDefaultAsync(
                record => record.TenantCode == tenantCode
                    && record.RecordType == recordType
                    && record.LookupKey == lookupKey,
                cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<AggregateRecord>> ListAsync(
        string tenantCode,
        string recordType,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var records = await db.BusinessRecords
            .AsNoTracking()
            .Where(record => record.TenantCode == tenantCode && record.RecordType == recordType)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return records.OrderByDescending(record => record.CreatedAt).ToList();
    }

    public async Task<IReadOnlyList<AggregateRecord>> ListByParentAsync(
        string tenantCode,
        string recordType,
        Guid parentId,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var records = await db.BusinessRecords
            .AsNoTracking()
            .Where(record => record.TenantCode == tenantCode
                && record.RecordType == recordType
                && record.ParentId == parentId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return records.OrderBy(record => record.CreatedAt).ToList();
    }

    public async Task<IReadOnlyList<AggregateRecord>> ListByOwnerAsync(
        string tenantCode,
        string recordType,
        Guid ownerId,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var records = await db.BusinessRecords
            .AsNoTracking()
            .Where(record => record.TenantCode == tenantCode
                && record.RecordType == recordType
                && record.OwnerId == ownerId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return records.OrderByDescending(record => record.CreatedAt).ToList();
    }

    public async Task<IReadOnlyList<AggregateRecord>> ListByScopeAsync(
        string tenantCode,
        string recordType,
        string scope,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var records = await db.BusinessRecords
            .AsNoTracking()
            .Where(record => record.TenantCode == tenantCode
                && record.RecordType == recordType
                && record.Scope == scope)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return records.OrderByDescending(record => record.CreatedAt).ToList();
    }

    public async Task<IReadOnlyList<AggregateRecord>> ListByStatusesAsync(
        string tenantCode,
        string recordType,
        IReadOnlyCollection<string> statuses,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(statuses);

        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var records = await db.BusinessRecords
            .AsNoTracking()
            .Where(record => record.TenantCode == tenantCode
                && record.RecordType == recordType
                && record.Status != null
                && statuses.Contains(record.Status))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return records.OrderBy(record => record.UpdatedAt).ToList();
    }

    public async Task<IReadOnlyList<AggregateRecord>> ListAllTenantsAsync(
        string recordType,
        IReadOnlyCollection<string> statuses,
        DateTimeOffset dueBefore,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(statuses);

        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var records = await db.BusinessRecords
            .AsNoTracking()
            .Where(record => record.RecordType == recordType
                && record.Status != null
                && statuses.Contains(record.Status)
                && record.UpdatedAt <= dueBefore)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return records.OrderBy(record => record.UpdatedAt).Take(500).ToList();
    }

    public async Task<IReadOnlyList<AggregateRecord>> ListAllBeforeAsync(
        string recordType,
        DateTimeOffset createdAtBefore,
        int limit,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var records = await db.BusinessRecords
            .AsNoTracking()
            .Where(record => record.RecordType == recordType && record.CreatedAt <= createdAtBefore)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return records.OrderBy(record => record.CreatedAt).Take(Math.Clamp(limit, 1, 500)).ToList();
    }

    public async Task InsertAsync(AggregateRecord record, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);

        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        db.BusinessRecords.Add(record);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> TryInsertAsync(AggregateRecord record, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);

        try
        {
            await InsertAsync(record, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (DbUpdateException)
        {
            return false;
        }
    }

    public async Task UpsertAsync(AggregateRecord record, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);

        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var existing = await db.BusinessRecords
            .FirstOrDefaultAsync(
                candidate => candidate.TenantCode == record.TenantCode
                    && candidate.RecordType == record.RecordType
                    && candidate.RecordId == record.RecordId,
                cancellationToken)
            .ConfigureAwait(false);

        if (existing is null)
        {
            db.BusinessRecords.Add(record);
        }
        else
        {
            existing.OwnerId = record.OwnerId;
            existing.ParentId = record.ParentId;
            existing.Status = record.Status;
            existing.Scope = record.Scope;
            existing.NaturalKey = record.NaturalKey;
            existing.LookupKey = record.LookupKey;
            existing.CreatedAt = record.CreatedAt;
            existing.UpdatedAt = record.UpdatedAt;
            existing.Payload = record.Payload;
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task SaveAsync(AggregateRecord record, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);

        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        db.BusinessRecords.Update(record);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task DeleteAsync(
        string tenantCode,
        string recordType,
        Guid recordId,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await db.BusinessRecords
            .Where(record => record.TenantCode == tenantCode
                && record.RecordType == recordType
                && record.RecordId == recordId)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<long> NextSequenceAsync(
        string tenantCode,
        string name,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        for (var attempt = 0; attempt < SequenceAttempts; attempt++)
        {
            try
            {
                await using var db = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
                var counter = await db.BusinessCounters
                    .FirstOrDefaultAsync(
                        candidate => candidate.TenantCode == tenantCode && candidate.Name == name,
                        cancellationToken)
                    .ConfigureAwait(false);

                var now = timeProvider.GetUtcNow();
                if (counter is null)
                {
                    counter = new BusinessCounter
                    {
                        TenantCode = tenantCode,
                        Name = name,
                        Value = 1,
                        UpdatedAt = now,
                    };
                    db.BusinessCounters.Add(counter);
                }
                else
                {
                    counter.Value++;
                    counter.UpdatedAt = now;
                }

                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                return counter.Value;
            }
            catch (DbUpdateException)
            {
                // Another instance won the race; retry with a fresh context.
                await Task.Delay(TimeSpan.FromMilliseconds(20 * (attempt + 1)), cancellationToken)
                    .ConfigureAwait(false);
            }
        }

        throw new InvalidOperationException($"Could not allocate sequence '{name}' for tenant '{tenantCode}'.");
    }
}

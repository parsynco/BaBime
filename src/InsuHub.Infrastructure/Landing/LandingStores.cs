using InsuHub.Application.Landing;
using InsuHub.Domain.Landing;
using InsuHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuHub.Infrastructure.Landing;

public sealed class EfLandingContentStore(IDbContextFactory<InsuHubDbContext> contextFactory) : ILandingContentStore
{
    public async Task<IReadOnlyList<LandingContentBlock>> ListAsync(CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await context.LandingContentBlocks
            .AsNoTracking()
            .OrderBy(block => block.Key)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<LandingContentBlock?> FindAsync(string key, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(key)) return null;
        var normalized = key.Trim().ToLowerInvariant();
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await context.LandingContentBlocks
            .AsNoTracking()
            .SingleOrDefaultAsync(block => block.Key == normalized, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task AddAsync(LandingContentBlock block, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(block);
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        context.LandingContentBlocks.Add(block);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> UpdateAsync(LandingContentBlock block, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(block);
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var existing = await context.LandingContentBlocks
            .SingleOrDefaultAsync(item => item.Key == block.Key, cancellationToken)
            .ConfigureAwait(false);
        if (existing is null) return false;
        existing.Update(block.Title, block.Body, block.IsPublished);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<bool> DeleteAsync(string key, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(key)) return false;
        var normalized = key.Trim().ToLowerInvariant();
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var existing = await context.LandingContentBlocks
            .SingleOrDefaultAsync(block => block.Key == normalized, cancellationToken)
            .ConfigureAwait(false);
        if (existing is null) return false;
        context.LandingContentBlocks.Remove(existing);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }
}

public sealed class EfLandingLeadStore(IDbContextFactory<InsuHubDbContext> contextFactory) : ILandingLeadStore
{
    public async Task<IReadOnlyList<LandingLead>> ListAsync(CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await context.LandingLeads
            .AsNoTracking()
            .OrderByDescending(lead => lead.CreatedAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task AddAsync(LandingLead lead, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(lead);
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        context.LandingLeads.Add(lead);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var existing = await context.LandingLeads
            .SingleOrDefaultAsync(lead => lead.Id == id, cancellationToken)
            .ConfigureAwait(false);
        if (existing is null) return false;
        context.LandingLeads.Remove(existing);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }
}

public sealed class InMemoryLandingContentStore : ILandingContentStore
{
    private readonly object _gate = new();
    private readonly List<LandingContentBlock> _items = [];

    public Task<IReadOnlyList<LandingContentBlock>> ListAsync(CancellationToken cancellationToken = default)
    {
        lock (_gate) { return Task.FromResult<IReadOnlyList<LandingContentBlock>>(_items.OrderBy(i => i.Key).ToList()); }
    }

    public Task<LandingContentBlock?> FindAsync(string key, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(key)) return Task.FromResult<LandingContentBlock?>(null);
        var normalized = key.Trim().ToLowerInvariant();
        lock (_gate) { return Task.FromResult(_items.FirstOrDefault(i => i.Key == normalized)); }
    }

    public Task AddAsync(LandingContentBlock block, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(block);
        lock (_gate) { _items.Add(block); }
        return Task.CompletedTask;
    }

    public Task<bool> UpdateAsync(LandingContentBlock block, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(block);
        lock (_gate)
        {
            var existing = _items.FirstOrDefault(i => i.Key == block.Key);
            if (existing is null) return Task.FromResult(false);
            existing.Update(block.Title, block.Body, block.IsPublished);
            return Task.FromResult(true);
        }
    }

    public Task<bool> DeleteAsync(string key, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(key)) return Task.FromResult(false);
        var normalized = key.Trim().ToLowerInvariant();
        lock (_gate)
        {
            var existing = _items.FirstOrDefault(i => i.Key == normalized);
            if (existing is null) return Task.FromResult(false);
            _items.Remove(existing);
            return Task.FromResult(true);
        }
    }
}

public sealed class InMemoryLandingLeadStore : ILandingLeadStore
{
    private readonly object _gate = new();
    private readonly List<LandingLead> _items = [];

    public Task<IReadOnlyList<LandingLead>> ListAsync(CancellationToken cancellationToken = default)
    {
        lock (_gate) { return Task.FromResult<IReadOnlyList<LandingLead>>(_items.OrderByDescending(i => i.CreatedAt).ToList()); }
    }

    public Task AddAsync(LandingLead lead, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(lead);
        lock (_gate) { _items.Add(lead); }
        return Task.CompletedTask;
    }

    public Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            var existing = _items.FirstOrDefault(i => i.Id == id);
            if (existing is null) return Task.FromResult(false);
            _items.Remove(existing);
            return Task.FromResult(true);
        }
    }
}

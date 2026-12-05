using InsuHub.Application.Billing;
using InsuHub.Domain.Billing;
using InsuHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuHub.Infrastructure.Billing;

public sealed class EfInvoiceStore(IDbContextFactory<InsuHubDbContext> contextFactory) : IInvoiceStore
{
    public async Task<long> NextNumberAsync(CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        var last = await context.SubscriptionInvoices
            .OrderByDescending(invoice => invoice.Number)
            .Select(invoice => (long?)invoice.Number)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        return (last ?? 0) + 1;
    }

    public async Task AddAsync(SubscriptionInvoice invoice, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(invoice);

        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        context.SubscriptionInvoices.Add(invoice);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task SaveAsync(SubscriptionInvoice invoice, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(invoice);
        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        context.SubscriptionInvoices.Update(invoice);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<SubscriptionInvoice>> ListOverdueAsync(
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        var issued = await context.SubscriptionInvoices
            .Where(invoice => invoice.Status == SubscriptionInvoiceStatus.Issued)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return issued
            .Where(invoice => invoice.IsOverdue(now))
            .OrderBy(invoice => invoice.DueAt)
            .ToArray();
    }

    public async Task<SubscriptionInvoice?> FindAsync(
        string tenantCode,
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var code = Normalize(tenantCode);
        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        return await context.SubscriptionInvoices
            .AsNoTracking()
            .SingleOrDefaultAsync(
                invoice => invoice.Id == id && invoice.TenantCode == code,
                cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<SubscriptionInvoice>> ListAsync(
        string? tenantCode = null,
        CancellationToken cancellationToken = default)
    {
        var code = string.IsNullOrWhiteSpace(tenantCode) ? null : Normalize(tenantCode);
        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        var query = context.SubscriptionInvoices.AsNoTracking();
        if (code is not null)
        {
            query = query.Where(invoice => invoice.TenantCode == code);
        }

        // SQLite ORDER BY DateTimeOffset
        //.
        return await query
            .OrderByDescending(invoice => invoice.Number)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<bool> ExistsForPeriodAsync(
        string tenantCode,
        DateOnly periodStart,
        CancellationToken cancellationToken = default)
    {
        var code = Normalize(tenantCode);
        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        return await context.SubscriptionInvoices
            .AsNoTracking()
            .AnyAsync(
                invoice => invoice.TenantCode == code && invoice.PeriodStart == periodStart,
                cancellationToken)
            .ConfigureAwait(false);
    }

    private static string Normalize(string tenantCode) =>
        (tenantCode ?? string.Empty).Trim().ToLowerInvariant();
}

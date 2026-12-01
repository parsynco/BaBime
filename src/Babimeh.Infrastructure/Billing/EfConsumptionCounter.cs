using Babimeh.Application.Billing;
using Babimeh.Domain.Billing;
using Babimeh.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Babimeh.Infrastructure.Billing;

/// <summary>
/// Database-backed OCR/SMS consumption counter (FR-BIZ-002/003). Consumer services
/// (OTP) singleton scope
/// DbContext factory scope.
///
///.
/// </summary>
public sealed class EfConsumptionCounter(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider) : IConsumptionCounter
{
    public async Task RecordAsync(
        string tenantCode,
        string kind,
        int amount = 1,
        CancellationToken cancellationToken = default)
    {
        if (amount <= 0)
        {
            return;
        }

        var code = Domain.Tenancy.Tenant.NormalizeCode(tenantCode);
        var normalizedKind = TenantConsumption.NormalizeKind(kind);
        var now = timeProvider.GetUtcNow();
        var period = Period(now);

        for (var attempt = 0; attempt < 2; attempt++)
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<BabimehDbContext>>();
            await using var context = await factory
                .CreateDbContextAsync(cancellationToken)
                .ConfigureAwait(false);

            var existing = await context.TenantConsumptions
                .FindAsync([code, normalizedKind, period], cancellationToken)
                .ConfigureAwait(false);

            if (existing is null)
            {
                context.TenantConsumptions.Add(
                    TenantConsumption.Create(code, normalizedKind, period, amount, now));
            }
            else
            {
                existing.Increment(amount, now);
            }

            try
            {
                await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                return;
            }
            catch (DbUpdateException) when (attempt == 0)
            {
                // Record was created concurrently by another request; retry increment on second attempt.
            }
        }
    }

    public async Task<int> GetMonthlyAsync(
        string tenantCode,
        string kind,
        CancellationToken cancellationToken = default)
    {
        var code = Domain.Tenancy.Tenant.NormalizeCode(tenantCode);
        var normalizedKind = TenantConsumption.NormalizeKind(kind);
        var period = Period(timeProvider.GetUtcNow());

        await using var scope = scopeFactory.CreateAsyncScope();
        var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<BabimehDbContext>>();
        await using var context = await factory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        var row = await context.TenantConsumptions
            .AsNoTracking()
            .SingleOrDefaultAsync(
                item => item.TenantCode == code && item.Kind == normalizedKind && item.Period == period,
                cancellationToken)
            .ConfigureAwait(false);

        return row?.Count ?? 0;
    }

    internal static string Period(DateTimeOffset now) => $"{now.Year:D4}-{now.Month:D2}";
}

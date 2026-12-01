using Babimeh.Domain.Billing;
using Babimeh.Infrastructure.Billing;
using Microsoft.EntityFrameworkCore;

namespace Babimeh.Infrastructure.Persistence;

/// <summary>
///.
///.
/// </summary>
public static class BillingSeeder
{
    public static async Task SeedAsync(
        BabimehDbContext context,
        TimeProvider timeProvider,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(timeProvider);

        if (await context.SubscriptionPlans.AnyAsync(cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        var now = timeProvider.GetUtcNow();
        foreach (var plan in DefaultPlans.Create(now))
        {
            context.SubscriptionPlans.Add(plan);
        }

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

using InsuHub.Domain.Billing;
using InsuHub.Infrastructure.Billing;
using Microsoft.EntityFrameworkCore;

namespace InsuHub.Infrastructure.Persistence;

/// <summary>
/// </summary>
public static class BillingSeeder
{
    public static async Task SeedAsync(
        InsuHubDbContext context,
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

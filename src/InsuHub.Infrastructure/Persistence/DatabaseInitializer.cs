using InsuHub.Application.Identity;
using InsuHub.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace InsuHub.Infrastructure.Persistence;

public static class DatabaseInitializer
{
    /// <summary>
    ///: migration seed.
    /// production migration.
    /// </summary>
    public static async Task InitializeInsuHubDatabaseAsync(
        this IServiceProvider services,
        bool seedDevelopmentStaff,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(services);

        await using var scope = services.CreateAsyncScope();
        var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<InsuHubDbContext>>();
        var hasher = scope.ServiceProvider.GetRequiredService<IStaffPasswordHasher>();
        var seedOptions = scope.ServiceProvider.GetRequiredService<IOptions<StaffSeedOptions>>().Value;

        await using var context = await factory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        // SQLite uses EnsureCreated (no migration set); SQL Server and Postgres use the EF migration sets.
        if (context.Database.IsSqlite())
        {
            await context.Database.EnsureCreatedAsync(cancellationToken).ConfigureAwait(false);
        }
        else
        {
            await context.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
        }

        var timeProvider = scope.ServiceProvider.GetRequiredService<TimeProvider>();
        await PricingCatalogSeeder
            .SeedAsync(context, timeProvider, cancellationToken)
            .ConfigureAwait(false);
        await BillingSeeder
            .SeedAsync(context, timeProvider, cancellationToken)
            .ConfigureAwait(false);

        if (seedDevelopmentStaff)
        {
            await StaffSeeder
                .SeedAsync(context, seedOptions, hasher, cancellationToken)
                .ConfigureAwait(false);
        }
    }
}

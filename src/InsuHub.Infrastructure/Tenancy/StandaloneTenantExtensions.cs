using Microsoft.Extensions.DependencyInjection;

namespace InsuHub.Infrastructure.Tenancy;

public static class StandaloneTenantExtensions
{
    public static Task SeedStandaloneTenantAsync(this IServiceProvider services, CancellationToken cancellationToken = default) =>
        StandaloneTenantSeeder.SeedAsync(services, cancellationToken);
}
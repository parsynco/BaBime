using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Babimeh.Infrastructure.Persistence;

/// <summary>
/// design-time (dotnet ef) DI.
/// </summary>
public sealed class BabimehDbContextFactory : IDesignTimeDbContextFactory<BabimehDbContext>
{
    public BabimehDbContext CreateDbContext(string[] args)
    {
        var connectionString =
            Environment.GetEnvironmentVariable("ConnectionStrings__Default")
            ?? "Host=localhost;Database=babimeh;Username=babimeh;Password=babimeh";

        var options = new DbContextOptionsBuilder<BabimehDbContext>()
            .UseNpgsql(connectionString)
            .Options;

        return new BabimehDbContext(options, new DesignTenantContext());
    }
}

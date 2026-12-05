using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace InsuHub.Infrastructure.Persistence;

/// <summary>
/// design-time (dotnet ef) DI.
/// </summary>
public sealed class InsuHubDbContextFactory : IDesignTimeDbContextFactory<InsuHubDbContext>
{
    public InsuHubDbContext CreateDbContext(string[] args)
    {
        var connectionString =
            Environment.GetEnvironmentVariable("ConnectionStrings__Default")
            ?? "Host=localhost;Database=insuhub;Username=insuhub;Password=insuhub";

        var provider = Environment.GetEnvironmentVariable("Database__Provider");

        var options = new DbContextOptionsBuilder<InsuHubDbContext>();
        if (string.Equals(provider, "Sqlite", StringComparison.OrdinalIgnoreCase)
            || string.Equals(provider, "SQLite", StringComparison.OrdinalIgnoreCase))
        {
            options.UseSqlite(connectionString);
        }
        else if (string.Equals(provider, "SqlServer", StringComparison.OrdinalIgnoreCase)
                 || string.Equals(provider, "SQLServer", StringComparison.OrdinalIgnoreCase)
                 || string.Equals(provider, "MSSQL", StringComparison.OrdinalIgnoreCase))
        {
            options.UseSqlServer(connectionString, sql =>
            {
                sql.MigrationsAssembly("InsuHub.Infrastructure.SqlServerMigrations");
            });
        }
        else
        {
            options.UseNpgsql(connectionString);
        }

        return new InsuHubDbContext(options.Options, new DesignTenantContext());
    }
}
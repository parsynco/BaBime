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
            ?? "Data Source=localhost;Initial Catalog=insuhub;User Id=sa;Password=ChangeMe;Encrypt=False;TrustServerCertificate=True;";

        var provider = Environment.GetEnvironmentVariable("Database__Provider");

        var options = new DbContextOptionsBuilder<InsuHubDbContext>();
        if (string.Equals(provider, "Sqlite", StringComparison.OrdinalIgnoreCase)
            || string.Equals(provider, "SQLite", StringComparison.OrdinalIgnoreCase))
        {
            options.UseSqlite(connectionString);
        }
        else
        {
            // SQL Server is the default and supported production provider.
            options.UseSqlServer(connectionString, sql =>
            {
                sql.MigrationsAssembly("InsuHub.Infrastructure.SqlServerMigrations");
            });
        }

        return new InsuHubDbContext(options.Options, new DesignTenantContext());
    }
}
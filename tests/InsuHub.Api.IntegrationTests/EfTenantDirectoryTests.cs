using InsuHub.Application.Common;
using InsuHub.Domain.Tenancy;
using InsuHub.Infrastructure.Persistence;
using InsuHub.Infrastructure.Tenancy;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace InsuHub.Api.IntegrationTests;

public sealed class EfTenantDirectoryTests
{
    [Fact]
    public async Task ReadsSeededTenantWithBrandingAndNormalizesCode()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<InsuHubDbContext>()
            .UseSqlite(connection)
            .Options;
        var tenantContext = new PlatformTenantContext();

        await using (var context = new InsuHubDbContext(options, tenantContext))
        {
            await context.Database.EnsureCreatedAsync();
        }

        var directory = new EfTenantDirectory(new TestContextFactory(options, tenantContext));
        var tenant = Assert.IsType<Tenant>(await directory.FindByCodeAsync(" ALBORZ "));

        Assert.Equal("alborz", tenant.Code);
        Assert.Equal("کارگزاری البرز", tenant.Branding.DisplayName);
        Assert.Equal(TenantStatus.Active, tenant.Status);
        Assert.True(tenant.IsActive);

        var suspended = Assert.IsType<Tenant>(
            await directory.FindByCodeAsync("suspended-broker"));
        Assert.False(suspended.IsActive);
    }

    private sealed class TestContextFactory(
        DbContextOptions<InsuHubDbContext> options,
        ITenantContext tenantContext) : IDbContextFactory<InsuHubDbContext>
    {
        public InsuHubDbContext CreateDbContext() => new(options, tenantContext);
    }

    private sealed class PlatformTenantContext : ITenantContext
    {
        public bool IsAuthenticated => false;

        public string? TenantCode => null;

        public Guid? UserId => null;

        public bool IsPlatformAdmin => true;
    }
}

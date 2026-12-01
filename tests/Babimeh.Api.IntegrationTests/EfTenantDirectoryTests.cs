using Babimeh.Application.Common;
using Babimeh.Domain.Tenancy;
using Babimeh.Infrastructure.Persistence;
using Babimeh.Infrastructure.Tenancy;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Babimeh.Api.IntegrationTests;

public sealed class EfTenantDirectoryTests
{
    [Fact]
    public async Task ReadsSeededTenantWithBrandingAndNormalizesCode()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<BabimehDbContext>()
            .UseSqlite(connection)
            .Options;
        var tenantContext = new PlatformTenantContext();

        await using (var context = new BabimehDbContext(options, tenantContext))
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
        DbContextOptions<BabimehDbContext> options,
        ITenantContext tenantContext) : IDbContextFactory<BabimehDbContext>
    {
        public BabimehDbContext CreateDbContext() => new(options, tenantContext);
    }

    private sealed class PlatformTenantContext : ITenantContext
    {
        public bool IsAuthenticated => false;

        public string? TenantCode => null;

        public Guid? UserId => null;

        public bool IsPlatformAdmin => true;
    }
}

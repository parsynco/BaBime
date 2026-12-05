using InsuHub.Application.Common;
using InsuHub.Domain.Identity;
using InsuHub.Infrastructure.Identity;
using InsuHub.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace InsuHub.Api.IntegrationTests;

public sealed class EfStaffDirectoryTests
{
    [Fact]
    public async Task TenantFilterHidesOtherTenantsButEmailLookupStaysGlobal()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<InsuHubDbContext>()
            .UseSqlite(connection)
            .Options;
        var tenantContext = new MutableTenantContext
        {
            IsPlatformAdmin = true,
        };

        await using (var context = new InsuHubDbContext(options, tenantContext))
        {
            await context.Database.EnsureCreatedAsync();
            context.StaffUsers.AddRange(
                User("demo@example.test", "demo-broker", StaffRoles.TenantAdmin),
                User("alborz@example.test", "alborz", StaffRoles.TenantAdmin),
                User("platform@example.test", null, StaffRoles.PlatformAdmin));
            await context.SaveChangesAsync();
        }

        var directory = new EfStaffDirectory(new TestContextFactory(options, tenantContext));

        tenantContext.IsPlatformAdmin = false;
        tenantContext.TenantCode = "demo-broker";

        var visible = await directory.ListAsync();
        Assert.Single(visible);
        Assert.Equal("demo@example.test", visible[0].Email);
        Assert.Equal(1, await directory.CountAsync());

        var otherTenant = await directory.FindByEmailAsync(" ALBORZ@EXAMPLE.TEST ");
        Assert.NotNull(otherTenant);
        Assert.Equal("alborz", otherTenant.TenantCode);

        tenantContext.TenantCode = null;
        Assert.Empty(await directory.ListAsync());

        tenantContext.IsPlatformAdmin = true;
        Assert.Equal(3, await directory.CountAsync());
    }

    [Fact]
    public async Task TenantListingAndWritesPersistRoleStatusAndDeletion()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<InsuHubDbContext>()
            .UseSqlite(connection)
            .Options;
        var tenantContext = new MutableTenantContext
        {
            IsPlatformAdmin = true,
        };
        var factory = new TestContextFactory(options, tenantContext);

        StaffUser demo;
        StaffUser other;
        await using (var context = new InsuHubDbContext(options, tenantContext))
        {
            await context.Database.EnsureCreatedAsync();
            demo = User("demo@example.test", "demo-broker", StaffRoles.IssuanceExpert);
            other = User("other@example.test", "alborz", StaffRoles.TenantAdmin);
            context.StaffUsers.AddRange(demo, other);
            await context.SaveChangesAsync();
        }

        tenantContext.IsPlatformAdmin = false;
        tenantContext.TenantCode = "demo-broker";
        var directory = new EfStaffDirectory(factory);

        var listed = await directory.ListForTenantAsync("demo-broker");
        Assert.Single(listed);
        Assert.Equal("demo@example.test", listed[0].Email);

        var loaded = await directory.FindByIdAsync(demo.Id);
        Assert.NotNull(loaded);
        loaded.ChangeRole(StaffRoles.TenantFinance);
        loaded.Suspend();
        Assert.True(await directory.UpdateAsync(loaded));

        var reloaded = await directory.FindByIdAsync(demo.Id);
        Assert.NotNull(reloaded);
        Assert.Equal(StaffRoles.TenantFinance, reloaded.Role);
        Assert.Equal(StaffUserStatus.Suspended, reloaded.Status);

        var invited = StaffUser.Create(
            "new@example.test",
            "کاربر جدید",
            "not-used-in-this-test",
            StaffRoles.IssuanceExpert,
            "demo-broker",
            StaffUserStatus.Invited);
        await directory.AddAsync(invited);
        Assert.Equal(2, (await directory.ListForTenantAsync("demo-broker")).Count);

        Assert.True(await directory.DeleteAsync(invited.Id));
        Assert.Null(await directory.FindByIdAsync(invited.Id));
        Assert.False(await directory.UpdateAsync(invited));
        Assert.Single(await directory.ListForTenantAsync("demo-broker"));
    }

    private static StaffUser User(string email, string? tenantCode, string role) =>
        StaffUser.Create(email, email, "not-used-in-this-test", role, tenantCode);

    private sealed class TestContextFactory(
        DbContextOptions<InsuHubDbContext> options,
        ITenantContext tenantContext) : IDbContextFactory<InsuHubDbContext>
    {
        public InsuHubDbContext CreateDbContext() => new(options, tenantContext);
    }

    private sealed class MutableTenantContext : ITenantContext
    {
        public bool IsAuthenticated => true;

        public string? TenantCode { get; set; }

        public Guid? UserId => null;

        public bool IsPlatformAdmin { get; set; }
    }
}

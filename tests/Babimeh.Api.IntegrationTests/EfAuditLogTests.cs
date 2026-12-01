using Babimeh.Application.Auditing;
using Babimeh.Application.Common;
using Babimeh.Domain.Auditing;
using Babimeh.Infrastructure.Auditing;
using Babimeh.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Babimeh.Api.IntegrationTests;

public sealed class EfAuditLogTests
{
    [Fact]
    public async Task RecentHidesOtherTenantsAndAnonymousUsersSeeNothing()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<BabimehDbContext>()
            .UseSqlite(connection)
            .Options;
        var tenantContext = new MutableTenantContext { IsPlatformAdmin = true };
        var factory = new TestContextFactory(options, tenantContext);

        await using (var context = new BabimehDbContext(options, tenantContext))
        {
            await context.Database.EnsureCreatedAsync();
            context.AuditLogs.AddRange(
                Log("demo-broker", "demo.event"),
                Log("alborz", "alborz.event"),
                Log(null, "platform.event"));
            await context.SaveChangesAsync();
        }

        var audit = new EfAuditLog(factory, tenantContext);
        Assert.Equal(3, (await audit.RecentAsync()).Count);

        tenantContext.IsPlatformAdmin = false;
        tenantContext.TenantCode = "demo-broker";
        var visible = await audit.RecentAsync();
        Assert.Single(visible);
        Assert.Equal("demo.event", visible[0].Action);

        tenantContext.TenantCode = null;
        Assert.Empty(await audit.RecentAsync());
    }

    [Fact]
    public async Task SearchFiltersByActorAndActionInsideTenantScope()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<BabimehDbContext>()
            .UseSqlite(connection)
            .Options;
        var tenantContext = new MutableTenantContext
        {
            TenantCode = "demo-broker",
        };
        var factory = new TestContextFactory(options, tenantContext);

        await using (var context = new BabimehDbContext(options, tenantContext))
        {
            await context.Database.EnsureCreatedAsync();
            context.AuditLogs.AddRange(
                Log("demo-broker", "staff.invited", "admin@demo.local"),
                Log("demo-broker", "staff.suspended", "admin@demo.local"),
                Log("demo-broker", "staff.invite_accepted", "expert@demo.local"),
                Log("alborz", "staff.invited", "admin@alborz.local"));
            await context.SaveChangesAsync();
        }

        var audit = new EfAuditLog(factory, tenantContext);

        var all = await audit.SearchAsync(new AuditQuery());
        Assert.Equal(3, all.Count);

        var byAction = await audit.SearchAsync(new AuditQuery(Action: "staff.invited"));
        Assert.Single(byAction);
        Assert.Equal("admin@demo.local", byAction[0].ActorEmail);

        var byActor = await audit.SearchAsync(new AuditQuery(ActorEmail: "EXPERT@"));
        Assert.Single(byActor);
        Assert.Equal("staff.invite_accepted", byActor[0].Action);

        tenantContext.IsPlatformAdmin = true;
        Assert.Equal(2, (await audit.SearchAsync(new AuditQuery(Action: "staff.invited"))).Count);
    }

    private static AuditLog Log(string? tenantCode, string action, string? actorEmail = null) => new()
    {
        TenantCode = tenantCode,
        Action = action,
        ActorEmail = actorEmail,
        Summary = action,
    };

    private sealed class TestContextFactory(
        DbContextOptions<BabimehDbContext> options,
        ITenantContext tenantContext) : IDbContextFactory<BabimehDbContext>
    {
        public BabimehDbContext CreateDbContext() => new(options, tenantContext);
    }

    private sealed class MutableTenantContext : ITenantContext
    {
        public bool IsAuthenticated => true;

        public string? TenantCode { get; set; }

        public Guid? UserId => null;

        public bool IsPlatformAdmin { get; set; }
    }
}

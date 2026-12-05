using InsuHub.Application.Common;
using InsuHub.Domain.Identity;
using InsuHub.Infrastructure.Identity;
using InsuHub.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace InsuHub.Api.IntegrationTests;

/// <summary>: single-use.</summary>
public sealed class StaffInvitationPersistenceTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Lifetime = TimeSpan.FromHours(72);

    [Fact]
    public async Task InvitationIsHashedSingleUseAndReplacedByNewerOne()
    {
        await using var database = await TestDatabase.CreateAsync();
        var store = database.CreateStore();
        var user = await database.SeedUserAsync("invitee@example.test");

        var first = await store.IssueAsync(user.Id, "demo-broker", Lifetime);
        Assert.False(string.IsNullOrWhiteSpace(first.Token));

        var stored = await database.ReadInvitationsAsync();
        var row = Assert.Single(stored);
        Assert.Equal(InvitationTokenHash(first.Token), row.TokenHash);
        Assert.NotEqual(first.Token, row.TokenHash);

        var peek = await store.PeekAsync(first.Token);
        Assert.NotNull(peek);
        Assert.Equal(user.Id, peek.UserId);
        Assert.Equal("demo-broker", peek.TenantCode);

        //.
        var second = await store.IssueAsync(user.Id, "demo-broker", Lifetime);
        Assert.Null(await store.PeekAsync(first.Token));
        Assert.Single(await database.ReadInvitationsAsync());

        var redeemed = await store.RedeemAsync(second.Token);
        Assert.NotNull(redeemed);
        Assert.Equal(user.Id, redeemed.UserId);

        Assert.Null(await store.RedeemAsync(second.Token));
        Assert.Empty(await database.ReadInvitationsAsync());
    }

    [Fact]
    public async Task ExpiredOrRevokedInvitationIsNotUsable()
    {
        await using var database = await TestDatabase.CreateAsync();
        var store = database.CreateStore();
        var user = await database.SeedUserAsync("invitee@example.test");

        var issued = await store.IssueAsync(user.Id, "demo-broker", Lifetime);
        database.Time.Advance(Lifetime + TimeSpan.FromMinutes(1));

        Assert.Null(await store.PeekAsync(issued.Token));
        Assert.Empty(await database.ReadInvitationsAsync());

        var fresh = await store.IssueAsync(user.Id, "demo-broker", Lifetime);
        await store.RevokeForUserAsync(user.Id);
        Assert.Null(await store.PeekAsync(fresh.Token));
    }

    private static string InvitationTokenHash(string token) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes(token)))
            .ToLowerInvariant();

    private sealed class TestDatabase : IAsyncDisposable
    {
        private readonly SqliteConnection _connection;
        private readonly DbContextOptions<InsuHubDbContext> _options;
        private readonly MutableTenantContext _tenantContext = new() { IsPlatformAdmin = true };

        private TestDatabase(SqliteConnection connection)
        {
            _connection = connection;
            _options = new DbContextOptionsBuilder<InsuHubDbContext>()
                .UseSqlite(connection)
                .Options;
            Time = new FakeTimeProvider(Now);
        }

        public FakeTimeProvider Time { get; }

        public static async Task<TestDatabase> CreateAsync()
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var database = new TestDatabase(connection);

            await using var context = database.CreateContext();
            await context.Database.EnsureCreatedAsync();
            return database;
        }

        public EfStaffInvitationStore CreateStore() =>
            new(new TestContextFactory(_options, _tenantContext), Time);

        public async Task<StaffUser> SeedUserAsync(string email)
        {
            var user = StaffUser.Create(
                email,
                "کاربر دعوتی",
                "not-used-in-this-test",
                StaffRoles.IssuanceExpert,
                "demo-broker");
            await using var context = CreateContext();
            context.StaffUsers.Add(user);
            await context.SaveChangesAsync();
            return user;
        }

        public async Task<IReadOnlyList<StaffInvitation>> ReadInvitationsAsync()
        {
            await using var context = CreateContext();
            return await context.StaffInvitations.AsNoTracking().ToListAsync();
        }

        public InsuHubDbContext CreateContext() => new(_options, _tenantContext);

        public ValueTask DisposeAsync() => _connection.DisposeAsync();
    }

    private sealed class TestContextFactory(
        DbContextOptions<InsuHubDbContext> options,
        ITenantContext tenantContext) : IDbContextFactory<InsuHubDbContext>
    {
        public InsuHubDbContext CreateDbContext() => new(options, tenantContext);
    }

    private sealed class MutableTenantContext : ITenantContext
    {
        public bool IsAuthenticated => true;

        public string? TenantCode => null;

        public Guid? UserId => null;

        public bool IsPlatformAdmin { get; set; }
    }

    private sealed class FakeTimeProvider(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset _now = start;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan delta) => _now += delta;
    }
}

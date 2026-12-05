using InsuHub.Application.Billing;
using InsuHub.Infrastructure.Billing;
using InsuHub.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace InsuHub.Api.IntegrationTests;

public sealed class ConsumptionCounterTests
{
    [Fact]
    public async Task InMemoryCounterIsPerTenantAndResetsInNewMonth()
    {
        var clock = new MutableTimeProvider(new DateTimeOffset(2026, 11, 30, 23, 59, 0, TimeSpan.Zero));
        var counter = new InMemoryConsumptionCounter(clock);

        await counter.RecordAsync("demo-broker", ConsumptionKinds.Sms);
        await counter.RecordAsync("Demo-Broker", ConsumptionKinds.Sms);
        await counter.RecordAsync("demo-broker", ConsumptionKinds.Ocr, 2);

        Assert.Equal(2, await counter.GetMonthlyAsync("demo-broker", ConsumptionKinds.Sms));
        Assert.Equal(2, await counter.GetMonthlyAsync("demo-broker", ConsumptionKinds.Ocr));
        Assert.Equal(0, await counter.GetMonthlyAsync("alborz", ConsumptionKinds.Sms));
        Assert.Equal(2, await counter.GetMonthlyAsync("demo-broker", ConsumptionKinds.Sms.ToUpperInvariant()));

        clock.Now = new DateTimeOffset(2026, 12, 1, 0, 0, 1, TimeSpan.Zero);

        Assert.Equal(0, await counter.GetMonthlyAsync("demo-broker", ConsumptionKinds.Sms));
        Assert.Equal(0, await counter.GetMonthlyAsync("demo-broker", ConsumptionKinds.Ocr));
    }

    [Fact]
    public async Task DatabaseCounterSurvivesNewStoreInstance()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();

        var tenantContext = new MutableTenantContext { IsPlatformAdmin = true };
        var services = new ServiceCollection();
        services.AddSingleton<InsuHub.Application.Common.ITenantContext>(tenantContext);
        services.AddSingleton(TimeProvider.System);
        services.AddDbContextFactory<InsuHubDbContext>(options => options.UseSqlite(connection));
        services.AddSingleton<IConsumptionCounter, EfConsumptionCounter>();
        await using var provider = services.BuildServiceProvider();

        await using (var scope = provider.CreateAsyncScope())
        {
            var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<InsuHubDbContext>>();
            await using var context = await factory.CreateDbContextAsync();
            await context.Database.EnsureCreatedAsync();
        }

        var first = provider.GetRequiredService<IConsumptionCounter>();
        await first.RecordAsync("demo-broker", ConsumptionKinds.Ocr, 4);
        await first.RecordAsync("demo-broker", ConsumptionKinds.Ocr, 2);
        await first.RecordAsync("demo-broker", ConsumptionKinds.Sms);
        await first.RecordAsync("alborz", ConsumptionKinds.Ocr);

        // DB (/).
        var second = new EfConsumptionCounter(provider.GetRequiredService<IServiceScopeFactory>(), TimeProvider.System);
        Assert.Equal(6, await second.GetMonthlyAsync("demo-broker", ConsumptionKinds.Ocr));
        Assert.Equal(1, await second.GetMonthlyAsync("demo-broker", ConsumptionKinds.Sms));
        Assert.Equal(1, await second.GetMonthlyAsync("alborz", ConsumptionKinds.Ocr));
        Assert.Equal(0, await second.GetMonthlyAsync("suspended-broker", ConsumptionKinds.Ocr));
    }

    private sealed class MutableTenantContext : InsuHub.Application.Common.ITenantContext
    {
        public bool IsAuthenticated => true;

        public string? TenantCode { get; set; }

        public Guid? UserId => null;

        public bool IsPlatformAdmin { get; set; }
    }

    private sealed class MutableTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }
}

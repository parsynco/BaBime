using InsuHub.Application.Common;
using InsuHub.Application.Customers;
using InsuHub.Application.Experts;
using InsuHub.Application.Notifications;
using InsuHub.Infrastructure;
using InsuHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace InsuHub.Api.IntegrationTests;

public sealed class DurableP2StoreTests : IDisposable
{
    private readonly string _databasePath = Path.Combine(
        Path.GetTempPath(),
        $"insuhub-p2-{Guid.NewGuid():N}.db");

    [Fact]
    public async Task SavedVehicleSurvivesRestart()
    {
        var customerId = Guid.NewGuid();
        var vehicleId = Guid.NewGuid();
        await using (var provider = BuildProvider())
        {
            await using var scope = provider.CreateAsyncScope();
            var store = scope.ServiceProvider.GetRequiredService<ISavedVehicleStore>();
            await store.UpsertAsync(new SavedVehicle(vehicleId, "demo-broker", customerId, "12ب34567", "خودرو", null, 1390, null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));
        }

        await using (var provider = BuildProvider())
        {
            await using var scope = provider.CreateAsyncScope();
            var store = scope.ServiceProvider.GetRequiredService<ISavedVehicleStore>();
            var found = await store.FindAsync("demo-broker", customerId, vehicleId);
            Assert.NotNull(found);
            Assert.Equal("12ب34567", found.Plate);
        }
    }

    [Fact]
    public async Task CaseNoteSurvivesRestart()
    {
        var orderId = Guid.NewGuid().ToString();
        var noteId = Guid.NewGuid();
        await using (var provider = BuildProvider())
        {
            await using var scope = provider.CreateAsyncScope();
            var store = scope.ServiceProvider.GetRequiredService<ICaseNoteStore>();
            await store.AddAsync(new CaseNote(noteId, orderId, Guid.NewGuid(), "کارشناس", "یادداشت", DateTimeOffset.UtcNow), "demo-broker");
        }

        await using (var provider = BuildProvider())
        {
            await using var scope = provider.CreateAsyncScope();
            var store = scope.ServiceProvider.GetRequiredService<ICaseNoteStore>();
            var notes = await store.ListForOrderAsync("demo-broker", orderId);
            Assert.Single(notes);
        }
    }

    [Fact]
    public async Task NotificationPreferenceSurvivesRestart()
    {
        var ownerId = Guid.NewGuid();
        await using (var provider = BuildProvider())
        {
            await using var scope = provider.CreateAsyncScope();
            var store = scope.ServiceProvider.GetRequiredService<INotificationPreferenceStore>();
            await store.UpsertAsync("demo-broker", new NotificationPreference(ownerId, "customer", false, true, true, DateTimeOffset.UtcNow));
        }

        await using (var provider = BuildProvider())
        {
            await using var scope = provider.CreateAsyncScope();
            var store = scope.ServiceProvider.GetRequiredService<INotificationPreferenceStore>();
            var pref = await store.FindAsync("demo-broker", ownerId, "customer");
            Assert.NotNull(pref);
            Assert.False(pref.SmsEnabled);
        }
    }

    [Fact]
    public async Task RejectionReasonSurvivesRestart()
    {
        await using (var provider = BuildProvider())
        {
            await using var scope = provider.CreateAsyncScope();
            var store = scope.ServiceProvider.GetRequiredService<IRejectionReasonStore>();
            await store.UpsertAsync(new RejectionReason(Guid.NewGuid(), "platform", "TEST", "عنوان", null, true, false, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));
        }

        await using (var provider = BuildProvider())
        {
            await using var scope = provider.CreateAsyncScope();
            var store = scope.ServiceProvider.GetRequiredService<IRejectionReasonStore>();
            var found = await store.FindByCodeAsync("TEST");
            Assert.NotNull(found);
        }
    }

    private ServiceProvider BuildProvider()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = $"Data Source={_databasePath}",
                ["Database:Provider"] = "Sqlite",
                ["Encryption:Passphrase"] = "durable-test-passphrase",
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IHostEnvironment>(new TestHostEnvironment());
        services.AddScoped<ITenantContext, TestTenantContext>();
        services.AddInsuHubInfrastructure(configuration);

        var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true,
        });

        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<InsuHubDbContext>().Database.EnsureCreated();

        return provider;
    }

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (File.Exists(_databasePath)) File.Delete(_databasePath);
    }

    private sealed class TestTenantContext : ITenantContext
    {
        public bool IsAuthenticated => false;
        public string? TenantCode => null;
        public Guid? UserId => null;
        public bool IsPlatformAdmin => true;
    }

    private sealed class TestHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Testing";
        public string ApplicationName { get; set; } = "InsuHub.Api.IntegrationTests";
        public string ContentRootPath { get; set; } = Path.GetTempPath();
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}

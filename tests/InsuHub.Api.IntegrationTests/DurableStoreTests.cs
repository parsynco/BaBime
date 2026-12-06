using InsuHub.Application.Common;
using InsuHub.Application.Inquiries;
using InsuHub.Application.Orders;
using InsuHub.Application.Policies;
using InsuHub.Domain.Inquiries;
using InsuHub.Domain.Policies;
using InsuHub.Infrastructure;
using InsuHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace InsuHub.Api.IntegrationTests;

/// <summary>
/// Verifies that business aggregates survive a full provider rebuild (process restart equivalent)
/// when a SQLite connection string is configured.
/// </summary>
public sealed class DurableStoreTests : IDisposable
{
    private readonly string _databasePath = Path.Combine(
        Path.GetTempPath(),
        $"insuhub-durable-{Guid.NewGuid():N}.db");

    private readonly string _documentRoot = Path.Combine(
        Path.GetTempPath(),
        $"insuhub-docs-{Guid.NewGuid():N}");

    [Fact]
    public async Task InquirySurvivesProviderRestart()
    {
        var inquiryId = Guid.NewGuid();
        var customerId = Guid.NewGuid();

        await using (var provider = BuildProvider())
        {
            await using var scope = provider.CreateAsyncScope();
            var store = scope.ServiceProvider.GetRequiredService<IInquiryStore>();
            var inquiry = new Inquiry(
                inquiryId,
                "demo-broker",
                customerId,
                InquiryInput.Create("12ب345-67", "0012345678", "1370/01/01", "09121234567", "1234567890"));

            await store.AddAsync(inquiry);
        }

        await using (var provider = BuildProvider())
        {
            await using var scope = provider.CreateAsyncScope();
            var store = scope.ServiceProvider.GetRequiredService<IInquiryStore>();
            var reloaded = await store.FindAsync("demo-broker", inquiryId);

            Assert.NotNull(reloaded);
            Assert.Equal(customerId, reloaded.CustomerId);
            Assert.Equal(InquiryStatus.Running, reloaded.Status);
            Assert.Equal(Enum.GetValues<VerificationServiceKind>().Length, reloaded.Services.Count);
        }
    }

    [Fact]
    public async Task OrderNumbersContinueAfterRestart()
    {
        long first;
        await using (var provider = BuildProvider())
        {
            await using var scope = provider.CreateAsyncScope();
            var orders = scope.ServiceProvider.GetRequiredService<IOrderStore>();
            first = await orders.NextOrderNumberAsync("demo-broker");
        }

        await using (var provider = BuildProvider())
        {
            await using var scope = provider.CreateAsyncScope();
            var orders = scope.ServiceProvider.GetRequiredService<IOrderStore>();
            var second = await orders.NextOrderNumberAsync("demo-broker");

            Assert.Equal(first + 1, second);
        }
    }

    [Fact]
    public async Task PolicyDocumentIsStoredOnDiskAndReadableAfterRestart()
    {
        var policyId = Guid.NewGuid();
        var bytes = "%PDF-1.7 durable policy"u8.ToArray();

        await using (var provider = BuildProvider())
        {
            await using var scope = provider.CreateAsyncScope();
            var policies = scope.ServiceProvider.GetRequiredService<IPolicyStore>();
            var documents = scope.ServiceProvider.GetRequiredService<IPolicyDocumentStore>();

            await policies.AddAsync(new Policy(
                policyId,
                "demo-broker",
                Guid.NewGuid().ToString(),
                Guid.NewGuid(),
                "company-a",
                "شرکت الف",
                "P-100",
                null,
                "third-party",
                new DateOnly(2026, 1, 1),
                new DateOnly(2027, 1, 1),
                DateTimeOffset.UtcNow,
                IssueMode.Auto,
                "12ب34567",
                "0012345678",
                5_000_000));

            await documents.SaveAsync(policyId, new PolicyDocument(bytes, "application/pdf", "policy.pdf"));
        }

        Assert.True(File.Exists(Path.Combine(_documentRoot, "demo-broker", "policies", $"{policyId:N}.pdf")));

        await using (var provider = BuildProvider())
        {
            await using var scope = provider.CreateAsyncScope();
            var documents = scope.ServiceProvider.GetRequiredService<IPolicyDocumentStore>();
            var document = await documents.GetAsync(policyId);

            Assert.NotNull(document);
            Assert.Equal(bytes, document.Content);
            Assert.Equal("application/pdf", document.ContentType);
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
                ["Policies:DocumentStorageRoot"] = _documentRoot,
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

        if (File.Exists(_databasePath))
        {
            File.Delete(_databasePath);
        }

        if (Directory.Exists(_documentRoot))
        {
            Directory.Delete(_documentRoot, recursive: true);
        }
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

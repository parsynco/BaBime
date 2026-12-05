using InsuHub.Application.Auditing;
using InsuHub.Application.Experts;
using InsuHub.Application.Orders;
using InsuHub.Application.Tenancy;
using InsuHub.Domain.Orders;
using InsuHub.Domain.Tenancy;
using InsuHub.Infrastructure.Experts;
using InsuHub.Infrastructure.Orders;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace InsuHub.Api.IntegrationTests;

/// <summary>worker SLA (FR-EXP-012).</summary>
public sealed class ReviewSlaWorkerTests
{
    private static readonly DateTimeOffset Now = new(2026, 2, 1, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task MarksOverdueCasesOncePerTenantAndAudits()
    {
        var store = new InMemoryOrderStore();
        var overdue = ReviewOrder(Now.AddHours(-2), "demo-broker");
        var fresh = ReviewOrder(Now.AddMinutes(-5), "demo-broker");
        var otherTenant = ReviewOrder(Now.AddHours(-3), "other-broker");
        await store.AddAsync(overdue);
        await store.AddAsync(fresh);
        await store.AddAsync(otherTenant);

        var audit = new CapturingAuditLog();
        var worker = CreateWorker(store, ["demo-broker", "other-broker"], audit);

        var marked = await worker.ScanAsync();

        Assert.Equal(2, marked);
        Assert.NotNull(overdue.SlaBreachedAt);
        Assert.Null(fresh.SlaBreachedAt);
        Assert.NotNull(otherTenant.SlaBreachedAt);
        Assert.Equal(2, audit.Entries.Count(e => e.Action == "expert.sla_breached"));
        Assert.All(audit.Entries, e => Assert.False(string.IsNullOrWhiteSpace(e.TenantCode)));

        //.
        Assert.Equal(0, await worker.ScanAsync());
        Assert.Equal(2, audit.Entries.Count);
    }

    [Fact]
    public async Task IgnoresCasesThatLeftTheQueue()
    {
        var store = new InMemoryOrderStore();
        var resolved = ReviewOrder(Now.AddHours(-2), "demo-broker");
        resolved.StartIssuing(Now.AddHours(-1), "staff");
        resolved.MarkIssued(Guid.NewGuid(), Now.AddMinutes(-90), "staff");
        await store.AddAsync(resolved);

        var worker = CreateWorker(store, ["demo-broker"], new CapturingAuditLog());

        Assert.Equal(0, await worker.ScanAsync());
        Assert.Null(resolved.SlaBreachedAt);
    }

    private static ReviewSlaWorker CreateWorker(
        InMemoryOrderStore store,
        string[] tenantCodes,
        IAuditLog audit)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IOrderStore>(store);
        services.AddSingleton<ITenantDirectory>(new StubTenantDirectory(tenantCodes));
        services.AddSingleton(audit);
        services.AddSingleton<IAuditLog>(audit);
        var provider = services.BuildServiceProvider();

        return new ReviewSlaWorker(
            provider.GetRequiredService<IServiceScopeFactory>(),
            new ExpertQueueOptions { SlaMinutes = 30 },
            new FixedTimeProvider(Now),
            NullLogger<ReviewSlaWorker>.Instance);
    }

    private static Order ReviewOrder(DateTimeOffset paidAt, string tenantCode)
    {
        var order = new Order(
            Guid.NewGuid().ToString(),
            1000 + Random.Shared.Next(1, 9000),
            tenantCode,
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "asia",
            "بیمه آسیا",
            39_200_000,
            paidAt.AddMinutes(-1));
        order.Accept(paidAt.AddMinutes(-1), TimeSpan.FromMinutes(30));
        order.MarkPaid(Guid.NewGuid(), paidAt);
        order.RequireReview(paidAt.AddSeconds(5), "ISSUER_DOWN");
        return order;
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class CapturingAuditLog : IAuditLog
    {
        public List<AuditEntry> Entries { get; } = [];

        public Task RecordAsync(AuditEntry entry, CancellationToken cancellationToken = default)
        {
            Entries.Add(entry);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<AuditRecord>> RecentAsync(
            int take = 50,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<AuditRecord>>([]);

        public Task<IReadOnlyList<AuditRecord>> SearchAsync(
            AuditQuery query,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<AuditRecord>>([]);
    }

    private sealed class StubTenantDirectory(string[] codes) : ITenantDirectory
    {
        private readonly List<Tenant> _tenants = codes
            .Select(code => new Tenant
            {
                Code = code,
                Branding = new TenantBranding
                {
                    DisplayName = code,
                    PrimaryColor = "#0f766e",
                    SecondaryColor = "#115e59",
                },
            })
            .ToList();

        public Task<Tenant?> FindByCodeAsync(string code, CancellationToken cancellationToken = default) =>
            Task.FromResult(_tenants.FirstOrDefault(t => t.Code == code));

        public Task<IReadOnlyList<Tenant>> ListAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<Tenant>>(_tenants);

        public Task CreateAsync(Tenant tenant, CancellationToken cancellationToken = default)
        {
            _tenants.Add(tenant);
            return Task.CompletedTask;
        }

        public Task<bool> UpdateAsync(Tenant tenant, CancellationToken cancellationToken = default) =>
            Task.FromResult(true);
    }
}

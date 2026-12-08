using InsuHub.Application.Billing;
using InsuHub.Application.Common;
using InsuHub.Application.Identity;
using InsuHub.Application.Sellers;
using InsuHub.Domain.Identity;
using InsuHub.Infrastructure.Billing;
using InsuHub.Infrastructure.Identity;
using InsuHub.Infrastructure.Persistence;
using InsuHub.Infrastructure.Sellers;

namespace InsuHub.Domain.Tests;

public sealed class InstallmentServiceTests
{
    private static AggregateInstallmentService CreateService()
    {
        var repo = new InMemoryAggregateRepository();
        return new AggregateInstallmentService(repo, TimeProvider.System);
    }

    [Fact]
    public async Task ScheduleMathIncludesDownPaymentInterestRoundingRemainder()
    {
        var service = CreateService();
        var plan = await service.CreatePlanAsync("demo", new InstallmentPlanCommand("3 قسط", 3, 30, 20, 5, 0, 0));

        var schedule = await service.CreateScheduleAsync("demo", plan.Id, "order-1", 10000, new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));

        Assert.Equal(4, schedule.Count);
        Assert.Equal(2100, schedule[0].Amount);
        Assert.Equal(2800, schedule[1].Amount);
        Assert.Equal(2800, schedule[2].Amount);
        Assert.Equal(2800, schedule[3].Amount);
        Assert.Equal(10500, schedule.Sum(i => i.Amount));
    }

    [Fact]
    public async Task ScheduleMathLastInstallmentAbsorbsRemainder()
    {
        var service = CreateService();
        var plan = await service.CreatePlanAsync("demo", new InstallmentPlanCommand("3 قسط", 3, 30, 0, 0, 0, 0));

        var schedule = await service.CreateScheduleAsync("demo", plan.Id, "order-2", 100, new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));

        Assert.Equal([33, 33, 34], schedule.Select(i => i.Amount).ToArray());
        Assert.Equal(100, schedule.Sum(i => i.Amount));
    }

    [Fact]
    public async Task CreateScheduleRejectsAmountOutsidePlanRange()
    {
        var service = CreateService();
        var plan = await service.CreatePlanAsync("demo", new InstallmentPlanCommand("bounded", 2, 30, 0, 0, 1000, 2000));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.CreateScheduleAsync("demo", plan.Id, "order-3", 500, DateTimeOffset.UtcNow));
    }

    [Fact]
    public async Task MarkPaidMarksInstallment()
    {
        var service = CreateService();
        var plan = await service.CreatePlanAsync("demo", new InstallmentPlanCommand("p", 2, 30, 0, 0, 0, 0));
        var schedule = await service.CreateScheduleAsync("demo", plan.Id, "order-4", 1000, DateTimeOffset.UtcNow);

        await service.MarkPaidAsync("demo", schedule[0].Id, "REF-1", DateTimeOffset.UtcNow);
        var after = await service.ListByOrderAsync("demo", "order-4");
        Assert.Equal(InsuHub.Domain.Billing.InstallmentStatus.Paid, after[0].Status);
        Assert.Equal("REF-1", after[0].ReferenceId);
    }
}

public sealed class SellerServiceTests
{
    private sealed class FakeTenantContext : ITenantContext
    {
        public bool IsAuthenticated => true;
        public string? TenantCode => "demo";
        public Guid? UserId => null;
        public bool IsPlatformAdmin => false;
    }

    [Fact]
    public async Task CreateListSuspendActivateSeller()
    {
        var hasher = new Pbkdf2PasswordHasher();
        var store = new InMemoryStaffStore(Microsoft.Extensions.Options.Options.Create(new StaffSeedOptions()), hasher);
        var ctx = new FakeTenantContext();
        var directory = new InMemoryStaffDirectory(store, ctx);
        var repo = new InMemoryAggregateRepository();
        var service = new StaffSellerService(directory, hasher, repo, TimeProvider.System);

        var created = await service.CreateAsync(new CreateSellerCommand("demo", "seller@example.com", "Seller 1", "Pass123456!", null));

        Assert.Equal("seller@example.com", created.Email);
        Assert.Equal("Active", created.Status);

        var listed = await service.ListAsync("demo");
        Assert.Single(listed);
        Assert.Equal(created.Id, listed[0].Id);

        await service.SuspendAsync("demo", created.Id);
        var afterSuspend = await service.ListAsync("demo");
        Assert.Equal("Suspended", afterSuspend[0].Status);

        await service.ActivateAsync("demo", created.Id);
        var afterActivate = await service.ListAsync("demo");
        Assert.Equal("Active", afterActivate[0].Status);
    }
}
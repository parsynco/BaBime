using Babimeh.Application.Billing;
using Babimeh.Application.Identity;
using Babimeh.Application.Notifications;
using Babimeh.Domain.Billing;
using Babimeh.Domain.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace Babimeh.Api.IntegrationTests;

/// <summary>FR-BIZ-013/014/016/017: lifecycle behavior through the real service and stores.</summary>
public sealed class BillingLifecycleIntegrationTests
{
    [Fact]
    public async Task AutoRenewIssuesOneInvoiceAndAdvancesThePeriod()
    {
        using var factory = new BabimehWebApplicationFactory();
        using var scope = factory.Services.CreateScope();
        var now = DateTimeOffset.UtcNow;
        await SeedPlanAsync(scope, now);
        var subscriptions = scope.ServiceProvider.GetRequiredService<ITenantSubscriptionStore>();
        var invoices = scope.ServiceProvider.GetRequiredService<IInvoiceStore>();
        var lifecycle = scope.ServiceProvider.GetRequiredService<ISubscriptionLifecycleService>();

        var subscription = TenantSubscription.Create("demo-broker", "lifecycle", BillingPeriods.Monthly, now.AddDays(-40));
        var originalEnd = subscription.CurrentPeriodEnd;
        await subscriptions.UpsertAsync(subscription);

        var first = await lifecycle.RunAsync(now);

        Assert.Equal(1, first.InvoicesIssued);
        var renewed = await subscriptions.FindAsync("demo-broker");
        Assert.NotNull(renewed);
        Assert.True(renewed.CurrentPeriodEnd > originalEnd);
        var issued = await invoices.ListAsync("demo-broker");
        Assert.Single(issued);

        var second = await lifecycle.RunAsync(now);

        Assert.Equal(0, second.InvoicesIssued);
        Assert.Single(await invoices.ListAsync("demo-broker"));
    }

    [Fact]
    public async Task ExpiredTrialBecomesBillableAndEndsTheTrial()
    {
        using var factory = new BabimehWebApplicationFactory();
        using var scope = factory.Services.CreateScope();
        var now = DateTimeOffset.UtcNow;
        await SeedPlanAsync(scope, now);
        var subscriptions = scope.ServiceProvider.GetRequiredService<ITenantSubscriptionStore>();
        var invoices = scope.ServiceProvider.GetRequiredService<IInvoiceStore>();
        var lifecycle = scope.ServiceProvider.GetRequiredService<ISubscriptionLifecycleService>();

        var subscription = TenantSubscription.Create("demo-broker", "lifecycle", BillingPeriods.Monthly, now);
        subscription.StartTrial(now.AddDays(1), now);
        await subscriptions.UpsertAsync(subscription);

        var report = await lifecycle.RunAsync(now.AddDays(2));

        Assert.Equal(1, report.InvoicesIssued);
        var converted = await subscriptions.FindAsync("demo-broker");
        Assert.NotNull(converted);
        Assert.Null(converted.TrialEndsAt);
        Assert.Single(await invoices.ListAsync("demo-broker"));
    }

    [Fact]
    public async Task ReminderStagesAreSentOnceAtThirtyFourteenAndSevenDays()
    {
        using var factory = new BabimehWebApplicationFactory();
        using var scope = factory.Services.CreateScope();
        var start = new DateTimeOffset(2026, 5, 10, 10, 0, 0, TimeSpan.Zero);
        var now = new DateTimeOffset(2026, 5, 20, 10, 0, 0, TimeSpan.Zero);
        var subscriptions = scope.ServiceProvider.GetRequiredService<ITenantSubscriptionStore>();
        var lifecycle = scope.ServiceProvider.GetRequiredService<ISubscriptionLifecycleService>();
        var notifications = scope.ServiceProvider.GetRequiredService<IInAppNotificationService>();
        var staff = scope.ServiceProvider.GetRequiredService<IStaffDirectory>();

        var subscription = TenantSubscription.Create("demo-broker", "lifecycle", BillingPeriods.Monthly, start);
        await subscriptions.UpsertAsync(subscription);
        var admin = (await staff.ListForTenantAsync("demo-broker"))
            .Single(user => user.Role == StaffRoles.TenantAdmin);

        await lifecycle.RunAsync(now);
        Assert.Single(await ReminderNotificationsAsync(notifications, admin));

        await lifecycle.RunAsync(now.AddDays(7));
        await lifecycle.RunAsync(now.AddDays(14));

        var reminders = await ReminderNotificationsAsync(notifications, admin);
        Assert.Equal(3, reminders.Count);
        var stages = await subscriptions.FindAsync("demo-broker");
        Assert.NotNull(stages);
        Assert.Equal(7, stages.ReminderStage);

        var duplicate = await lifecycle.RunAsync(now.AddDays(14));
        Assert.Equal(0, duplicate.RemindersSent);
        Assert.Equal(3, (await ReminderNotificationsAsync(notifications, admin)).Count);
    }

    [Fact]
    public async Task ThirdFailedInvoiceSuspendsTheSubscription()
    {
        using var factory = new BabimehWebApplicationFactory();
        using var scope = factory.Services.CreateScope();
        var now = DateTimeOffset.UtcNow;
        await SeedPlanAsync(scope, now);
        var subscriptions = scope.ServiceProvider.GetRequiredService<ITenantSubscriptionStore>();
        var invoiceService = scope.ServiceProvider.GetRequiredService<IInvoiceService>();
        var lifecycle = scope.ServiceProvider.GetRequiredService<ISubscriptionLifecycleService>();

        var subscription = TenantSubscription.Create("demo-broker", "lifecycle", BillingPeriods.Monthly, now);
        subscription.SetAutoRenew(false, now);
        await subscriptions.UpsertAsync(subscription);
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        for (var index = 3; index >= 1; index--)
        {
            var result = await invoiceService.IssueAsync(
                "admin@babimeh.local",
                actorId: null,
                "demo-broker",
                today.AddMonths(-index));
            Assert.True(result.Succeeded, result.ErrorMessage);
        }

        var report = await lifecycle.RunAsync(now.AddDays(30));

        Assert.Equal(3, report.InvoicesFailed);
        var suspended = await subscriptions.FindAsync("demo-broker");
        Assert.NotNull(suspended);
        Assert.True(suspended.IsSuspended);
        Assert.Equal(3, suspended.FailedInvoiceCount);
    }

    private static async Task SeedPlanAsync(IServiceScope scope, DateTimeOffset now)
    {
        var plans = scope.ServiceProvider.GetRequiredService<ISubscriptionPlanStore>();
        await plans.AddAsync(SubscriptionPlan.Create(
            "lifecycle",
            "Lifecycle Test",
            monthlyPrice: 5_000_000,
            annualPrice: 50_000_000,
            maxUsers: 10,
            maxCasesPerMonth: 1_000,
            ocrQuota: 500,
            smsQuota: 1_000,
            modules: "third_party,body",
            createdAt: now));
    }

    private static Task<IReadOnlyList<InAppNotification>> ReminderNotificationsAsync(
        IInAppNotificationService notifications,
        StaffUser admin) =>
        notifications.ListAsync(
            admin.TenantCode!,
            admin.Id,
            NotificationOwnerTypes.Staff,
            unreadOnly: false,
            take: 200);
}

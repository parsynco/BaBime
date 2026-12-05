using InsuHub.Application.Auditing;
using InsuHub.Application.Billing;
using InsuHub.Application.Identity;
using InsuHub.Application.Notifications;
using InsuHub.Domain.Billing;
using InsuHub.Domain.Identity;
using Microsoft.Extensions.Logging;

namespace InsuHub.Infrastructure.Billing;

/// <summary>
/// FR-BIZ-013/014/016/017: renewal, reminders, trial, and failed-payment suspension.
/// </summary>
public sealed partial class SubscriptionLifecycleService(
    ITenantSubscriptionStore subscriptions,
    IInvoiceService invoices,
    IInvoiceStore invoiceStore,
    IStaffDirectory staff,
    IInAppNotificationService notifications,
    IAuditLog audit,
    TimeProvider timeProvider,
    ILogger<SubscriptionLifecycleService> logger) : ISubscriptionLifecycleService
{
    private static readonly int[] ReminderStages = [30, 14, 7];
    public async Task<SubscriptionLifecycleReport> RunAsync(
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        var all = await subscriptions.ListAsync(cancellationToken).ConfigureAwait(false);
        var overdue = await invoiceStore.ListOverdueAsync(now, cancellationToken).ConfigureAwait(false);
        var failed = 0;

        foreach (var invoice in overdue)
        {
            var result = await invoices.MarkFailedAsync(
                invoice.TenantCode,
                invoice.Id,
                "مهلت پرداخت صورتحساب بدون وصول وجه پایان یافت.",
                actorId: null,
                cancellationToken).ConfigureAwait(false);
            if (!result.Succeeded)
            {
                continue;
            }

            failed++;
            await NotifyTenantAdminsAsync(
                invoice.TenantCode,
                "صورت‌حساب اشتراک پرداخت نشد",
                $"صورت‌حساب {invoice.InvoiceNo} با مبلغ {invoice.TotalAmount:N0} ریال از مهلت گذشته است. پس از سه صورت‌حساب ناموفق، سرویس معلق می‌شود.",
                cancellationToken).ConfigureAwait(false);
        }

        var issued = 0;
        var reminders = 0;
        foreach (var subscription in all)
        {
            if (subscription.CurrentPeriodEnd is null)
            {
                subscription.AdvancePeriod(now);
                await subscriptions.UpsertAsync(subscription, cancellationToken).ConfigureAwait(false);
            }

            if (subscription.TrialEndsAt is { } trialEnd && trialEnd <= now)
            {
                subscription.EndTrial(now);
                await subscriptions.UpsertAsync(subscription, cancellationToken).ConfigureAwait(false);
                await NotifyTenantAdminsAsync(
                    subscription.TenantCode,
                    "دوره آزمایشی پایان یافت",
                    "دوره آزمایشی به پایان رسید و صورتحساب دوره جدید صادر شد. برای ادامه سرویس، پرداخت را تکمیل کنید.",
                    cancellationToken).ConfigureAwait(false);
            }

            if (!subscription.IsSuspended
                && subscription.AutoRenew
                && subscription.CurrentPeriodEnd <= DateOnly.FromDateTime(now.UtcDateTime)
                && !subscription.IsTrialActive(now))
            {
                var startsAt = subscription.CurrentPeriodEnd!.Value.AddDays(1);
                var result = await invoices.IssueAsync(
                    "system@insuhub.local",
                    actorId: null,
                    subscription.TenantCode,
                    startsAt,
                    cancellationToken).ConfigureAwait(false);

                if (result.Succeeded)
                {
                    subscription.AdvancePeriod(now);
                    await subscriptions.UpsertAsync(subscription, cancellationToken).ConfigureAwait(false);
                    issued++;
                    await audit.RecordAsync(
                        new AuditEntry(
                            "billing.auto_renewed",
                            $"دوره جدید اشتراک تا {subscription.CurrentPeriodEnd:yyyy-MM-dd} تمدید شد.",
                            TenantCode: subscription.TenantCode,
                            EntityType: "tenant_subscription",
                            EntityId: subscription.TenantCode),
                        cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    LogRenewalFailure(logger, subscription.TenantCode, result.ErrorCode);
                }
            }

            if (!subscription.IsSuspended
                && subscription.AutoRenew
                && subscription.CurrentPeriodEnd is { } periodEnd)
            {
                var daysLeft = periodEnd.DayNumber - DateOnly.FromDateTime(now.UtcDateTime).DayNumber;
                // FR-BIZ-014: one reminder per 30/14/7-day threshold, never repeated for the same stage.
                var stage = ReminderStages
                    .Where(threshold => daysLeft <= threshold)
                    .DefaultIfEmpty(0)
                    .Min();
                if (stage > 0 && subscription.ReminderStage != stage)
                {
                    await NotifyTenantAdminsAsync(
                        subscription.TenantCode,
                        "یادآوری تمدید اشتراک",
                        $"دوره فعلی اشتراک تا {periodEnd:yyyy-MM-dd} اعتبار دارد. برای جلوگیری از وقفه، وضعیت پرداخت را بررسی کنید.",
                        cancellationToken).ConfigureAwait(false);
                    subscription.RecordReminder(now, stage);
                    await subscriptions.UpsertAsync(subscription, cancellationToken).ConfigureAwait(false);
                    reminders++;
                }
            }

            if (subscription.IsTrialActive(now)
                && subscription.TrialEndsAt is { } trialEndSoon
                && trialEndSoon <= now.AddDays(3)
                && (subscription.LastReminderAt is null || subscription.LastReminderAt < now.AddHours(-20)))
            {
                await NotifyTenantAdminsAsync(
                    subscription.TenantCode,
                    "دوره آزمایشی در حال پایان است",
                    $"دوره آزمایشی تا {trialEndSoon:yyyy-MM-dd} فعال است؛ پس از آن صورتحساب دوره صادر می‌شود.",
                    cancellationToken).ConfigureAwait(false);
                subscription.RecordReminder(now);
                await subscriptions.UpsertAsync(subscription, cancellationToken).ConfigureAwait(false);
                reminders++;
            }
        }

        var suspended = all.Count(subscription => subscription.IsSuspended);
        LogRun(logger, all.Count, issued, reminders, failed, suspended);
        return new SubscriptionLifecycleReport(all.Count, issued, reminders, failed, suspended);
    }

    public async Task<PlanResult> SetContractDiscountAsync(
        string tenantCode,
        int percent,
        Guid? actorId,
        CancellationToken cancellationToken = default)
    {
        var subscription = await subscriptions.FindAsync(tenantCode, cancellationToken).ConfigureAwait(false);
        if (subscription is null)
        {
            return PlanResult.Fail("SUBSCRIPTION_NOT_FOUND", "اشتراک این کارگزاری یافت نشد.");
        }

        try
        {
            subscription.SetContractDiscount(percent, timeProvider.GetUtcNow());
        }
        catch (ArgumentOutOfRangeException)
        {
            return PlanResult.Fail("DISCOUNT_INVALID", "تخفیف قراردادی باید بین ۰ تا ۳۰ درصد باشد.");
        }

        await subscriptions.UpsertAsync(subscription, cancellationToken).ConfigureAwait(false);
        await RecordAuditAsync(
            "billing.contract_discount_updated",
            $"تخفیف قراردادی به {percent}٪ تغییر کرد.",
            subscription.TenantCode,
            actorId,
            cancellationToken).ConfigureAwait(false);
        return PlanResult.Ok();
    }

    public async Task<PlanResult> SetAutoRenewAsync(
        string tenantCode,
        bool enabled,
        Guid? actorId,
        CancellationToken cancellationToken = default)
    {
        var subscription = await subscriptions.FindAsync(tenantCode, cancellationToken).ConfigureAwait(false);
        if (subscription is null)
        {
            return PlanResult.Fail("SUBSCRIPTION_NOT_FOUND", "اشتراک این کارگزاری یافت نشد.");
        }

        subscription.SetAutoRenew(enabled, timeProvider.GetUtcNow());
        await subscriptions.UpsertAsync(subscription, cancellationToken).ConfigureAwait(false);
        await RecordAuditAsync(
            "billing.auto_renew_updated",
            enabled ? "تمدید خودکار فعال شد." : "تمدید خودکار غیرفعال شد.",
            tenantCode,
            actorId,
            cancellationToken).ConfigureAwait(false);
        return PlanResult.Ok();
    }

    public async Task<PlanResult> StartTrialAsync(
        string tenantCode,
        int days,
        Guid? actorId,
        CancellationToken cancellationToken = default)
    {
        if (days is < 1 or > 90)
        {
            return PlanResult.Fail("TRIAL_INVALID", "دوره آزمایشی باید بین ۱ تا ۹۰ روز باشد.");
        }

        var subscription = await subscriptions.FindAsync(tenantCode, cancellationToken).ConfigureAwait(false);
        if (subscription is null)
        {
            return PlanResult.Fail("SUBSCRIPTION_NOT_FOUND", "اشتراک این کارگزاری یافت نشد.");
        }

        var now = timeProvider.GetUtcNow();
        subscription.StartTrial(now.AddDays(days), now);
        await subscriptions.UpsertAsync(subscription, cancellationToken).ConfigureAwait(false);
        await RecordAuditAsync(
            "billing.trial_started",
            $"دوره آزمایشی {days} روزه آغاز شد.",
            tenantCode,
            actorId,
            cancellationToken).ConfigureAwait(false);
        return PlanResult.Ok();
    }

    public async Task<PlanResult> ResumeAsync(
        string tenantCode,
        Guid? actorId,
        CancellationToken cancellationToken = default)
    {
        var subscription = await subscriptions.FindAsync(tenantCode, cancellationToken).ConfigureAwait(false);
        if (subscription is null)
        {
            return PlanResult.Fail("SUBSCRIPTION_NOT_FOUND", "اشتراک این کارگزاری یافت نشد.");
        }

        subscription.Resume(timeProvider.GetUtcNow());
        await subscriptions.UpsertAsync(subscription, cancellationToken).ConfigureAwait(false);
        await RecordAuditAsync(
            "billing.subscription_resumed",
            "تعلیق اشتراک برداشته شد.",
            tenantCode,
            actorId,
            cancellationToken).ConfigureAwait(false);
        return PlanResult.Ok();
    }

    private async Task NotifyTenantAdminsAsync(
        string tenantCode,
        string title,
        string body,
        CancellationToken cancellationToken)
    {
        var admins = await staff.ListForTenantAsync(tenantCode, cancellationToken).ConfigureAwait(false);
        foreach (var admin in admins.Where(user => user.Role == StaffRoles.TenantAdmin))
        {
            await notifications.PublishAsync(
                tenantCode,
                admin.Id,
                NotificationOwnerTypes.Staff,
                title,
                body,
                "/admin/billing",
                cancellationToken).ConfigureAwait(false);
        }
    }

    private Task RecordAuditAsync(
        string action,
        string description,
        string tenantCode,
        Guid? actorId,
        CancellationToken cancellationToken) =>
        audit.RecordAsync(
            new AuditEntry(
                action,
                description,
                TenantCode: tenantCode,
                ActorId: actorId,
                EntityType: "tenant_subscription",
                EntityId: tenantCode),
            cancellationToken);

    [LoggerMessage(EventId = 6200, Level = LogLevel.Information, Message = "Subscription lifecycle scanned {Scanned} tenants: {Issued} renewals, {Reminders} reminders, {Failed} failures, {Suspended} suspended.")]
    private static partial void LogRun(ILogger logger, int scanned, int issued, int reminders, int failed, int suspended);

    [LoggerMessage(EventId = 6201, Level = LogLevel.Warning, Message = "Automatic renewal failed for tenant {TenantCode}: {ErrorCode}.")]
    private static partial void LogRenewalFailure(ILogger logger, string tenantCode, string? errorCode);
}

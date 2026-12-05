namespace InsuHub.Application.Billing;

/// <summary>FR-BIZ-013/014/016/017: periodic subscription lifecycle settings.</summary>
public sealed class SubscriptionLifecycleOptions
{
    public const string SectionName = "Billing:Lifecycle";

    public bool Enabled { get; set; } = true;

    public int ScanIntervalSeconds { get; set; } = 3600;

    public TimeSpan ScanInterval => TimeSpan.FromSeconds(Math.Clamp(ScanIntervalSeconds, 30, 86_400));
}

public sealed record SubscriptionLifecycleReport(
    int SubscriptionsScanned,
    int InvoicesIssued,
    int RemindersSent,
    int InvoicesFailed,
    int Suspended);

public interface ISubscriptionLifecycleService
{
    /// <summary>Issues renewals, sends reminders, and suspends tenants with overdue invoices.</summary>
    Task<SubscriptionLifecycleReport> RunAsync(
        DateTimeOffset now,
        CancellationToken cancellationToken = default);

    Task<PlanResult> SetContractDiscountAsync(
        string tenantCode,
        int percent,
        Guid? actorId,
        CancellationToken cancellationToken = default);

    Task<PlanResult> SetAutoRenewAsync(
        string tenantCode,
        bool enabled,
        Guid? actorId,
        CancellationToken cancellationToken = default);

    Task<PlanResult> StartTrialAsync(
        string tenantCode,
        int days,
        Guid? actorId,
        CancellationToken cancellationToken = default);

    Task<PlanResult> ResumeAsync(
        string tenantCode,
        Guid? actorId,
        CancellationToken cancellationToken = default);
}

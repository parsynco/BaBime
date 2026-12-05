using InsuHub.Domain.Billing;

namespace InsuHub.Application.Billing;

/// <summary> Subscription plans tenant (FR-ADM-006).</summary>
public interface ISubscriptionPlanStore
{
    Task<IReadOnlyList<SubscriptionPlan>> ListAsync(CancellationToken cancellationToken = default);

    Task<SubscriptionPlan?> FindAsync(string code, CancellationToken cancellationToken = default);

    Task AddAsync(SubscriptionPlan plan, CancellationToken cancellationToken = default);

    Task<bool> UpdateAsync(SubscriptionPlan plan, CancellationToken cancellationToken = default);
}

/// <summary>Current tenant subscriptions (FR-BIZ-001).</summary>
public interface ITenantSubscriptionStore
{
    Task<TenantSubscription?> FindAsync(string tenantCode, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<TenantSubscription>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary> A tenant subscription.</summary>
    Task UpsertAsync(TenantSubscription subscription, CancellationToken cancellationToken = default);
}

public sealed record PlanResult(bool Succeeded, string? ErrorCode, string? ErrorMessage)
{
    public static PlanResult Ok() => new(true, null, null);

    public static PlanResult Fail(string code, string message) => new(false, code, message);
}

public sealed record PlanInput(
    string Name,
    long MonthlyPrice,
    long AnnualPrice,
    int? MaxUsers,
    int? MaxCasesPerMonth,
    int? OcrQuota,
    int? SmsQuota,
    string? Modules,
    int QuarterlyDiscountPercent = 5,
    int YearlyDiscountPercent = 15);

/// <summary>
/// Usage limits and current usage for a tenant for plan comparison (FR-BIZ-002/003).
/// maxCasesPerMonth based on orders in current UTC month.
/// </summary>
public sealed record PlanUsage(
    string TenantCode,
    string PlanCode,
    string PlanName,
    string BillingPeriod,
    int ActiveUsers,
    int? MaxUsers,
    int CasesThisMonth,
    int? MaxCasesPerMonth,
    int OcrUsed,
    int? OcrQuota,
    int SmsUsed,
    int? SmsQuota)
{
    public bool UsersAtLimit => MaxUsers is { } max && ActiveUsers >= max;

    public bool CasesAtLimit => MaxCasesPerMonth is { } max && CasesThisMonth >= max;

    public bool OcrAtLimit => OcrQuota is { } max && OcrUsed >= max;

    public bool SmsAtLimit => SmsQuota is { } max && SmsUsed >= max;

    public int? UsersPercent => Percent(ActiveUsers, MaxUsers);

    public int? CasesPercent => Percent(CasesThisMonth, MaxCasesPerMonth);

    public int? OcrPercent => Percent(OcrUsed, OcrQuota);

    public int? SmsPercent => Percent(SmsUsed, SmsQuota);

    private static int? Percent(int used, int? max) => max is { } limit and > 0
        ? (int)Math.Round(100m * used / limit, MidpointRounding.AwayFromZero)
        : null;
}

/// <summary>
/// Tenant subscription (FR-ADM-006 FR-BIZ-001/002). Every change is audited
/// and takes effect without a new deployment.
/// </summary>
public interface IPlanService
{
    Task<IReadOnlyList<SubscriptionPlan>> ListPlansAsync(CancellationToken cancellationToken = default);

    Task<PlanResult> CreatePlanAsync(
        string actorEmail,
        Guid? actorId,
        string code,
        PlanInput input,
        CancellationToken cancellationToken = default);

    Task<PlanResult> UpdatePlanAsync(
        string actorEmail,
        Guid? actorId,
        string code,
        PlanInput input,
        CancellationToken cancellationToken = default);

    Task<PlanResult> SetPlanActiveAsync(
        string actorEmail,
        Guid? actorId,
        string code,
        bool active,
        CancellationToken cancellationToken = default);

    Task<TenantSubscription?> GetSubscriptionAsync(
        string tenantCode,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<TenantSubscription>> ListSubscriptionsAsync(
        CancellationToken cancellationToken = default);

    Task<PlanResult> AssignSubscriptionAsync(
        string actorEmail,
        Guid? actorId,
        string tenantCode,
        string planCode,
        string billingPeriod,
        CancellationToken cancellationToken = default);

    /// <summary>Tenant plan usage null means tenant has no registered subscription.</summary>
    Task<PlanUsage?> GetUsageAsync(
        string tenantCode,
        CancellationToken cancellationToken = default);
}

/// <summary> Subscription invoices (FR-BIZ-005).</summary>
public interface IInvoiceStore
{
    Task<long> NextNumberAsync(CancellationToken cancellationToken = default);

    Task AddAsync(SubscriptionInvoice invoice, CancellationToken cancellationToken = default);

    Task SaveAsync(SubscriptionInvoice invoice, CancellationToken cancellationToken = default);

    /// <summary>Invoices whose due date has passed but are still unpaid (FR-BIZ-017).</summary>
    Task<IReadOnlyList<SubscriptionInvoice>> ListOverdueAsync(
        DateTimeOffset now,
        CancellationToken cancellationToken = default);

    Task<SubscriptionInvoice?> FindAsync(
        string tenantCode,
        Guid id,
        CancellationToken cancellationToken = default);

    /// <summary>Descending list by issue date; null means all tenants.</summary>
    Task<IReadOnlyList<SubscriptionInvoice>> ListAsync(
        string? tenantCode = null,
        CancellationToken cancellationToken = default);

    /// <summary>Whether an invoice was already issued for this period start</summary>
    Task<bool> ExistsForPeriodAsync(
        string tenantCode,
        DateOnly periodStart,
        CancellationToken cancellationToken = default);
}

public sealed record InvoiceResult(
    bool Succeeded,
    string? ErrorCode,
    string? ErrorMessage,
    SubscriptionInvoice? Invoice = null)
{
    public static InvoiceResult Ok(SubscriptionInvoice invoice) => new(true, null, null, invoice);

    public static InvoiceResult Fail(string code, string message) => new(false, code, message);
}

/// <summary>
/// Subscription invoice (FR-BIZ-005 FR-BIZ-025). Amounts are calculated server-side
/// in whole rials, and every issuance is recorded in audit.
/// </summary>
public interface IInvoiceService
{
    Task<InvoiceResult> IssueAsync(
        string actorEmail,
        Guid? actorId,
        string tenantCode,
        DateOnly? periodStart = null,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<SubscriptionInvoice>> ListAsync(
        string? tenantCode = null,
        CancellationToken cancellationToken = default);

    Task<SubscriptionInvoice?> GetAsync(
        string tenantCode,
        Guid id,
        CancellationToken cancellationToken = default);

    /// <summary>Records settlement and lifts any subscription suspension (FR-BIZ-017).</summary>
    Task<InvoiceResult> MarkPaidAsync(
        string tenantCode,
        Guid invoiceId,
        Guid? actorId,
        CancellationToken cancellationToken = default);

    /// <summary>Records a failed collection attempt and suspends after three consecutive failures.</summary>
    Task<InvoiceResult> MarkFailedAsync(
        string tenantCode,
        Guid invoiceId,
        string reason,
        Guid? actorId,
        CancellationToken cancellationToken = default);

    /// <summary>Voids an issued invoice and re-issues a corrective invoice for the same period (FR-BIZ-020).</summary>
    Task<InvoiceResult> IssueCorrectiveAsync(
        string tenantCode,
        Guid originalInvoiceId,
        string reason,
        string actorEmail,
        Guid? actorId,
        CancellationToken cancellationToken = default);
}

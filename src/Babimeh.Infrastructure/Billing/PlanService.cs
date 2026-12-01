using Babimeh.Application.Auditing;
using Babimeh.Application.Billing;
using Babimeh.Application.Identity;
using Babimeh.Application.Orders;
using Babimeh.Application.Tenancy;
using Babimeh.Domain.Billing;
using Babimeh.Domain.Tenancy;

namespace Babimeh.Infrastructure.Billing;

/// <summary>
/// Tenant subscription (FR-ADM-006 FR-BIZ-001/002). Domain
/// Audit.
/// </summary>
public sealed class PlanService(
    ISubscriptionPlanStore plans,
    ITenantSubscriptionStore subscriptions,
    ITenantDirectory tenants,
    IStaffDirectory staff,
    IOrderStore orders,
    IAuditLog audit,
    IConsumptionCounter consumption,
    InvoiceOptions billingOptions,
    TimeProvider timeProvider) : IPlanService
{
    public Task<IReadOnlyList<SubscriptionPlan>> ListPlansAsync(
        CancellationToken cancellationToken = default) =>
        plans.ListAsync(cancellationToken);

    public async Task<PlanResult> CreatePlanAsync(
        string actorEmail,
        Guid? actorId,
        string code,
        PlanInput input,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        SubscriptionPlan plan;
        try
        {
            plan = SubscriptionPlan.Create(
                code,
                input.Name,
                input.MonthlyPrice,
                input.AnnualPrice,
                input.MaxUsers,
                input.MaxCasesPerMonth,
                input.OcrQuota,
                input.SmsQuota,
                input.Modules,
                isActive: true,
                createdAt: timeProvider.GetUtcNow(),
                quarterlyDiscountPercent: input.QuarterlyDiscountPercent,
                yearlyDiscountPercent: input.YearlyDiscountPercent);
        }
        catch (Exception ex) when (ex is ArgumentException or ArgumentOutOfRangeException)
        {
            return Invalid();
        }

        if (await plans.FindAsync(plan.Code, cancellationToken).ConfigureAwait(false) is not null)
        {
            return PlanResult.Fail("PLAN_EXISTS", "پلنی با این کد قبلاً ثبت شده است.");
        }

        await plans.AddAsync(plan, cancellationToken).ConfigureAwait(false);
        await RecordAuditAsync(
            "billing.plan_created",
            $"پلن «{plan.Name}» ({plan.Code}) ثبت شد.",
            actorEmail,
            actorId,
            plan.Code,
            cancellationToken).ConfigureAwait(false);

        return PlanResult.Ok();
    }

    public async Task<PlanResult> UpdatePlanAsync(
        string actorEmail,
        Guid? actorId,
        string code,
        PlanInput input,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        var plan = await plans.FindAsync(code, cancellationToken).ConfigureAwait(false);
        if (plan is null)
        {
            return PlanResult.Fail("PLAN_NOT_FOUND", "پلن یافت نشد.");
        }

        try
        {
            plan.Update(
                input.Name,
                input.MonthlyPrice,
                input.AnnualPrice,
                input.MaxUsers,
                input.MaxCasesPerMonth,
                input.OcrQuota,
                input.SmsQuota,
                input.Modules,
                timeProvider.GetUtcNow(),
                quarterlyDiscountPercent: input.QuarterlyDiscountPercent,
                yearlyDiscountPercent: input.YearlyDiscountPercent);
        }
        catch (Exception ex) when (ex is ArgumentException or ArgumentOutOfRangeException)
        {
            return Invalid();
        }

        if (!await plans.UpdateAsync(plan, cancellationToken).ConfigureAwait(false))
        {
            return PlanResult.Fail("PLAN_NOT_FOUND", "پلن یافت نشد.");
        }

        await RecordAuditAsync(
            "billing.plan_updated",
            $"پلن «{plan.Name}» ({plan.Code}) به‌روزرسانی شد.",
            actorEmail,
            actorId,
            plan.Code,
            cancellationToken).ConfigureAwait(false);

        return PlanResult.Ok();
    }

    public async Task<PlanResult> SetPlanActiveAsync(
        string actorEmail,
        Guid? actorId,
        string code,
        bool active,
        CancellationToken cancellationToken = default)
    {
        var plan = await plans.FindAsync(code, cancellationToken).ConfigureAwait(false);
        if (plan is null)
        {
            return PlanResult.Fail("PLAN_NOT_FOUND", "پلن یافت نشد.");
        }

        if (!active && plan.IsActive)
        {
            var all = await plans.ListAsync(cancellationToken).ConfigureAwait(false);
            var activePlans = all.Count(candidate => candidate.IsActive);
            if (activePlans <= 1)
            {
                return PlanResult.Fail(
                    "PLAN_LAST_ACTIVE",
                    "غیرفعال‌کردن آخرین پلن فعال مجاز نیست؛ ابتدا پلن دیگری را فعال کنید.");
            }
        }

        plan.SetActive(active, timeProvider.GetUtcNow());
        if (!await plans.UpdateAsync(plan, cancellationToken).ConfigureAwait(false))
        {
            return PlanResult.Fail("PLAN_NOT_FOUND", "پلن یافت نشد.");
        }

        await RecordAuditAsync(
            "billing.plan_status_changed",
            $"وضعیت پلن «{plan.Name}» به {(active ? "فعال" : "غیرفعال")} تغییر کرد.",
            actorEmail,
            actorId,
            plan.Code,
            cancellationToken).ConfigureAwait(false);

        return PlanResult.Ok();
    }

    public Task<TenantSubscription?> GetSubscriptionAsync(
        string tenantCode,
        CancellationToken cancellationToken = default) =>
        subscriptions.FindAsync(tenantCode, cancellationToken);

    public Task<IReadOnlyList<TenantSubscription>> ListSubscriptionsAsync(
        CancellationToken cancellationToken = default) =>
        subscriptions.ListAsync(cancellationToken);

    public async Task<PlanResult> AssignSubscriptionAsync(
        string actorEmail,
        Guid? actorId,
        string tenantCode,
        string planCode,
        string billingPeriod,
        CancellationToken cancellationToken = default)
    {
        var code = Tenant.NormalizeCode(tenantCode);
        var tenant = await tenants.FindByCodeAsync(code, cancellationToken).ConfigureAwait(false);
        if (tenant is null)
        {
            return PlanResult.Fail("TENANT_NOT_FOUND", "کارگزاری یافت نشد.");
        }

        SubscriptionPlan? plan;
        try
        {
            plan = await plans.FindAsync(planCode, cancellationToken).ConfigureAwait(false);
        }
        catch (ArgumentException)
        {
            return PlanResult.Fail("PLAN_INVALID", "کد پلن معتبر نیست.");
        }

        if (plan is null)
        {
            return PlanResult.Fail("PLAN_NOT_FOUND", "پلن یافت نشد.");
        }

        if (!plan.IsActive)
        {
            return PlanResult.Fail("PLAN_INACTIVE", "پلن غیرفعال قابل تخصیص نیست.");
        }

        var existing = await subscriptions.FindAsync(code, cancellationToken).ConfigureAwait(false);
        TenantSubscription subscription;
        try
        {
            if (existing is null)
            {
                var now = timeProvider.GetUtcNow();
                subscription = TenantSubscription.Create(
                    code,
                    plan.Code,
                    billingPeriod,
                    now);

                // FR-BIZ-016: paid plans start with an automatic trial period.
                if (billingOptions.TrialDays > 0 && plan.HasPrice)
                {
                    subscription.StartTrial(now.AddDays(billingOptions.TrialDays), now);
                }
            }
            else
            {
                existing.ChangePlan(plan.Code, billingPeriod, timeProvider.GetUtcNow());
                subscription = existing;
            }
        }
        catch (ArgumentException)
        {
            return PlanResult.Fail("BILLING_PERIOD_INVALID", "دوره صورتحساب نامعتبر است.");
        }

        await subscriptions.UpsertAsync(subscription, cancellationToken).ConfigureAwait(false);
        await RecordAuditAsync(
            "billing.subscription_assigned",
            $"اشتراک «{tenant.Branding.DisplayName}» روی پلن {plan.Name} ({BillingPeriods.DisplayName(subscription.BillingPeriod)}) ثبت شد.",
            actorEmail,
            actorId,
            code,
            cancellationToken).ConfigureAwait(false);

        return PlanResult.Ok();
    }

    public async Task<PlanUsage?> GetUsageAsync(
        string tenantCode,
        CancellationToken cancellationToken = default)
    {
        var code = Tenant.NormalizeCode(tenantCode);
        var subscription = await subscriptions.FindAsync(code, cancellationToken).ConfigureAwait(false);
        if (subscription is null)
        {
            return null;
        }

        var plan = await plans.FindAsync(subscription.PlanCode, cancellationToken).ConfigureAwait(false);
        if (plan is null)
        {
            return null;
        }

        var users = await staff.ListForTenantAsync(code, cancellationToken).ConfigureAwait(false);
        var tenantOrders = await orders.ListForTenantAsync(code, cancellationToken).ConfigureAwait(false);
        var now = timeProvider.GetUtcNow();
        var monthStart = new DateTimeOffset(now.Year, now.Month, 1, 0, 0, 0, TimeSpan.Zero);

        return new PlanUsage(
            code,
            plan.Code,
            plan.Name,
            subscription.BillingPeriod,
            users.Count(user => user.IsActive),
            plan.MaxUsers,
            tenantOrders.Count(order => order.CreatedAt >= monthStart),
            plan.MaxCasesPerMonth,
            await consumption.GetMonthlyAsync(code, ConsumptionKinds.Ocr, cancellationToken).ConfigureAwait(false),
            plan.OcrQuota,
            await consumption.GetMonthlyAsync(code, ConsumptionKinds.Sms, cancellationToken).ConfigureAwait(false),
            plan.SmsQuota);
    }

    private Task RecordAuditAsync(
        string action,
        string summary,
        string actorEmail,
        Guid? actorId,
        string entityId,
        CancellationToken cancellationToken) =>
        audit.RecordAsync(
            new AuditEntry(
                action,
                summary,
                ActorId: actorId,
                ActorEmail: actorEmail,
                EntityType: "subscription_plan",
                EntityId: entityId),
            cancellationToken);

    private static PlanResult Invalid() =>
        PlanResult.Fail(
            "PLAN_INPUT_INVALID",
            "ورودی نامعتبر است؛ کد، نام، قیمت‌ها (ریال) و سقف‌ها را بررسی کنید.");
}

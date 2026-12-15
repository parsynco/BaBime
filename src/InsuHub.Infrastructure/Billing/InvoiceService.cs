using InsuHub.Application.Auditing;
using InsuHub.Application.Billing;
using InsuHub.Domain.Billing;
using InsuHub.Infrastructure.Persistence;

namespace InsuHub.Infrastructure.Billing;

/// <summary>
/// Tenant subscription (FR-BIZ-005/007/008/025). VAT SaaS audit.
/// </summary>
public sealed class InvoiceService(
    ITenantSubscriptionStore subscriptions,
    ISubscriptionPlanStore plans,
    IInvoiceStore invoices,
    IAuditLog audit,
    InvoiceOptions options,
    TimeProvider timeProvider,
    IReferralCreditService? referralCredits = null,
    IConsumptionCounter? consumption = null) : IInvoiceService
{
    public async Task<InvoiceResult> IssueAsync(
        string actorEmail,
        Guid? actorId,
        string tenantCode,
        DateOnly? periodStart = null,
        CancellationToken cancellationToken = default)
    {
        var code = (tenantCode ?? string.Empty).Trim().ToLowerInvariant();
        if (code.Length == 0)
        {
            return InvoiceResult.Fail("TENANT_REQUIRED", "کارگزاری را انتخاب کنید.");
        }

        var subscription = await subscriptions.FindAsync(code, cancellationToken).ConfigureAwait(false);
        if (subscription is null)
        {
            return InvoiceResult.Fail(
                "INVOICE_NO_SUBSCRIPTION",
                "برای این کارگزاری اشتراکی ثبت نشده است؛ ابتدا پلن را تخصیص دهید.");
        }

        var plan = await plans.FindAsync(subscription.PlanCode, cancellationToken).ConfigureAwait(false);
        if (plan is null)
        {
            return InvoiceResult.Fail("INVOICE_PLAN_NOT_FOUND", "پلن اشتراک این کارگزاری یافت نشد.");
        }

        if (!plan.HasPrice)
        {
            return InvoiceResult.Fail(
                "INVOICE_PLAN_UNPRICED",
                "قیمت این پلن تعیین نشده است؛ ابتدا در «پلن‌ها و اشتراک» قیمت را ثبت کنید.");
        }

        var start = periodStart ?? DateOnly.FromDateTime(subscription.StartedAt.UtcDateTime);
        var priorInvoices = await invoices.ListAsync(code, cancellationToken).ConfigureAwait(false);
        var isFirstInvoice = priorInvoices.Count == 0;
        if (await invoices.ExistsForPeriodAsync(code, start, cancellationToken).ConfigureAwait(false))
        {
            return InvoiceResult.Fail(
                "INVOICE_EXISTS",
                "برای این دوره قبلاً صورتحساب صادر شده است.");
        }

        var now = timeProvider.GetUtcNow();
        var loyaltyPercent = subscription.IsLoyaltyEligible(now) ? options.LoyaltyDiscountPercent : 0;
        var proRataCredit = isFirstInvoice ? 0 : subscription.PendingProRataCredit;
        var consumptionAmount = 0L;
        if (consumption is not null && !isFirstInvoice)
        {
            var ocrUsed = await consumption.GetMonthlyAsync(code, ConsumptionKinds.Ocr, cancellationToken).ConfigureAwait(false);
            var smsUsed = await consumption.GetMonthlyAsync(code, ConsumptionKinds.Sms, cancellationToken).ConfigureAwait(false);
            var ocrExcess = plan.OcrQuota is { } ocrQuota ? Math.Max(0, ocrUsed - ocrQuota) : 0;
            var smsExcess = plan.SmsQuota is { } smsQuota ? Math.Max(0, smsUsed - smsQuota) : 0;
            consumptionAmount = ocrExcess * options.OcrExcessUnitPrice + smsExcess * options.SmsExcessUnitPrice;
        }

        InvoiceTotals totals;
        try
        {
            totals = SubscriptionInvoiceCalculator.Calculate(
                plan,
                subscription.BillingPeriod,
                options.VatPercent,
                consumptionAmount: consumptionAmount,
                contractDiscountPercent: subscription.ContractDiscountPercent,
                setupFeeAmount: isFirstInvoice ? plan.SetupFee : 0,
                proRataCredit: proRataCredit,
                loyaltyDiscountPercent: loyaltyPercent);
        }
        catch (Exception ex) when (ex is ArgumentException or ArgumentOutOfRangeException)
        {
            return InvoiceResult.Fail("INVOICE_INPUT_INVALID", "محاسبه صورتحساب با داده فعلی ممکنnist.");
        }

        var issuedAt = now;
        var invoice = SubscriptionInvoice.Issue(
            await invoices.NextNumberAsync(cancellationToken).ConfigureAwait(false),
            code,
            plan,
            subscription.BillingPeriod,
            start,
            totals,
            options.VatPercent,
            issuedAt);

        await invoices.AddAsync(invoice, cancellationToken).ConfigureAwait(false);
        if (proRataCredit > 0)
        {
            subscription.TakeProRataCredit(issuedAt);
            await subscriptions.UpsertAsync(subscription, cancellationToken).ConfigureAwait(false);
        }

        await audit.RecordAsync(
            new AuditEntry(
                "billing.invoice_issued",
                $"صورتحساب {invoice.InvoiceNo} برای دوره {start:yyyy-MM-dd} با مبلغ {invoice.TotalAmount} ریال صادر شد.",
                TenantCode: code,
                ActorId: actorId,
                ActorEmail: actorEmail,
                EntityType: "subscription_invoice",
                EntityId: invoice.Id.ToString()),
            cancellationToken).ConfigureAwait(false);

        return InvoiceResult.Ok(invoice);
    }

    public Task<IReadOnlyList<SubscriptionInvoice>> ListAsync(
        string? tenantCode = null,
        CancellationToken cancellationToken = default) => invoices.ListAsync(tenantCode, cancellationToken);

    public Task<SubscriptionInvoice?> GetAsync(
        string tenantCode,
        Guid id,
        CancellationToken cancellationToken = default) => invoices.FindAsync(tenantCode, id, cancellationToken);

    public async Task<InvoiceResult> MarkPaidAsync(
        string tenantCode,
        Guid invoiceId,
        Guid? actorId,
        CancellationToken cancellationToken = default)
    {
        var invoice = await invoices.FindAsync(tenantCode, invoiceId, cancellationToken).ConfigureAwait(false);
        if (invoice is null)
        {
            return InvoiceResult.Fail("INVOICE_NOT_FOUND", "صورت‌حساب یافت نشد.");
        }

        var now = timeProvider.GetUtcNow();
        invoice.MarkPaid(now);
        await invoices.SaveAsync(invoice, cancellationToken).ConfigureAwait(false);

        var subscription = await subscriptions.FindAsync(tenantCode, cancellationToken).ConfigureAwait(false);
        if (subscription is not null)
        {
            subscription.RecordInvoicePaid(now);
            if (subscription.CurrentPeriodEnd is null
                || subscription.CurrentPeriodEnd < invoice.PeriodEnd)
            {
                subscription.AdvancePeriod(now);
            }

            await subscriptions.UpsertAsync(subscription, cancellationToken).ConfigureAwait(false);
        }

        if (referralCredits is not null)
        {
            await referralCredits.ApplyAfterFirstPaymentAsync(tenantCode, cancellationToken).ConfigureAwait(false);
        }

        await audit.RecordAsync(
            new AuditEntry(
                "billing.invoice_paid",
                $"صورتحساب {invoice.InvoiceNo} پرداخت‌شده ثبت شد.",
                TenantCode: invoice.TenantCode,
                ActorId: actorId,
                EntityType: "subscription_invoice",
                EntityId: invoice.Id.ToString()),
            cancellationToken).ConfigureAwait(false);

        return InvoiceResult.Ok(invoice);
    }

    public async Task<InvoiceResult> MarkFailedAsync(
        string tenantCode,
        Guid invoiceId,
        string reason,
        Guid? actorId,
        CancellationToken cancellationToken = default)
    {
        var invoice = await invoices.FindAsync(tenantCode, invoiceId, cancellationToken).ConfigureAwait(false);
        if (invoice is null)
        {
            return InvoiceResult.Fail("INVOICE_NOT_FOUND", "صورت‌حساب یافت نشد.");
        }

        var now = timeProvider.GetUtcNow();
        invoice.MarkFailed(reason, now);
        await invoices.SaveAsync(invoice, cancellationToken).ConfigureAwait(false);

        var subscription = await subscriptions.FindAsync(tenantCode, cancellationToken).ConfigureAwait(false);
        if (subscription is not null && invoice.Status == SubscriptionInvoiceStatus.Failed)
        {
            subscription.RecordInvoiceFailed(now, options.SuspensionThreshold);
            await subscriptions.UpsertAsync(subscription, cancellationToken).ConfigureAwait(false);
        }

        await audit.RecordAsync(
            new AuditEntry(
                "billing.invoice_failed",
                $"صورتحساب {invoice.InvoiceNo} ناموفق ثبت شد: {reason}",
                TenantCode: invoice.TenantCode,
                ActorId: actorId,
                EntityType: "subscription_invoice",
                EntityId: invoice.Id.ToString()),
            cancellationToken).ConfigureAwait(false);

        return InvoiceResult.Ok(invoice);
    }

    public async Task<InvoiceResult> IssueCorrectiveAsync(
        string tenantCode,
        Guid originalInvoiceId,
        string reason,
        string actorEmail,
        Guid? actorId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        var code = (tenantCode ?? string.Empty).Trim().ToLowerInvariant();

        var original = await invoices.FindAsync(code, originalInvoiceId, cancellationToken).ConfigureAwait(false);
        if (original is null)
        {
            return InvoiceResult.Fail("INVOICE_NOT_FOUND", "صورت‌حساب اصلی یافت نشد.");
        }

        if (original.Status == SubscriptionInvoiceStatus.Paid)
        {
            return InvoiceResult.Fail("INVOICE_PAID", "صورت‌حساب پرداخت‌شده را نمی‌توان ابطال کرد؛ درخواست بازپرداخت ثبت کنید.");
        }

        var now = timeProvider.GetUtcNow();
        if (original.Status == SubscriptionInvoiceStatus.Issued)
        {
            original.Void(reason, now);
            await invoices.SaveAsync(original, cancellationToken).ConfigureAwait(false);
        }

        var subscription = await subscriptions.FindAsync(code, cancellationToken).ConfigureAwait(false);
        if (subscription is null)
        {
            return InvoiceResult.Fail("INVOICE_NO_SUBSCRIPTION", "برای این کارگزاری اشتراکی ثبت نشده است.");
        }

        var plan = await plans.FindAsync(subscription.PlanCode, cancellationToken).ConfigureAwait(false);
        if (plan is null || !plan.HasPrice)
        {
            return InvoiceResult.Fail("INVOICE_PLAN_NOT_FOUND", "پلن اشتراک معتبر نیست.");
        }

        InvoiceTotals totals;
        try
        {
            totals = SubscriptionInvoiceCalculator.Calculate(
                plan,
                subscription.BillingPeriod,
                options.VatPercent,
                contractDiscountPercent: subscription.ContractDiscountPercent,
                loyaltyDiscountPercent: subscription.IsLoyaltyEligible(now) ? options.LoyaltyDiscountPercent : 0);
        }
        catch (Exception ex) when (ex is ArgumentException or ArgumentOutOfRangeException)
        {
            return InvoiceResult.Fail("INVOICE_INPUT_INVALID", "محاسبه صورتحساب با داده فعلی ممکن نیست.");
        }

        var corrective = SubscriptionInvoice.Issue(
            await invoices.NextNumberAsync(cancellationToken).ConfigureAwait(false),
            code,
            plan,
            subscription.BillingPeriod,
            original.PeriodStart,
            totals,
            options.VatPercent,
            now);

        await invoices.AddAsync(corrective, cancellationToken).ConfigureAwait(false);
        await audit.RecordAsync(
            new AuditEntry(
                "billing.invoice_corrective",
                $"صورتحساب تصحیحی {corrective.InvoiceNo} برای دوره {original.PeriodStart:yyyy-MM-dd} صادر شد؛ اصلی: {original.InvoiceNo}؛ دلیل: {reason}",
                TenantCode: code,
                ActorId: actorId,
                ActorEmail: actorEmail,
                EntityType: "subscription_invoice",
                EntityId: corrective.Id.ToString()),
            cancellationToken).ConfigureAwait(false);

        return InvoiceResult.Ok(corrective);
    }
}

using InsuHub.Application.Auditing;
using InsuHub.Application.Billing;
using InsuHub.Application.Identity;
using InsuHub.Application.Notifications;
using InsuHub.Application.Tenancy;
using InsuHub.Domain.Identity;
using InsuHub.Domain.Tenancy;
using Microsoft.Extensions.Logging;

namespace InsuHub.Infrastructure.Billing;

/// <summary>FR-BIZ-010: both tenants receive one free month after the referred tenant pays once.</summary>
public sealed partial class ReferralCreditService(
    IReferralStore referrals,
    ITenantSubscriptionStore subscriptions,
    ITenantDirectory tenants,
    IStaffDirectory staff,
    IInAppNotificationService notifications,
    IAuditLog audit,
    TimeProvider timeProvider,
    ILogger<ReferralCreditService> logger) : IReferralCreditService
{
    public async Task<PlanResult> RegisterAsync(
        string referrerTenantCode,
        string referredTenantCode,
        Guid? actorId,
        CancellationToken cancellationToken = default)
    {
        string referrer;
        string referred;
        try
        {
            referrer = Tenant.NormalizeCode(referrerTenantCode);
            referred = Tenant.NormalizeCode(referredTenantCode);
        }
        catch (ArgumentException)
        {
            return PlanResult.Fail("REFERRAL_INVALID", "کد کارگزاری معرف یا معرفی‌شده معتبر نیست.");
        }

        if (referrer == referred)
        {
            return PlanResult.Fail("REFERRAL_SELF", "کارگزاری نمی‌تواند معرف خودش باشد.");
        }

        if (await tenants.FindByCodeAsync(referrer, cancellationToken).ConfigureAwait(false) is null
            || await tenants.FindByCodeAsync(referred, cancellationToken).ConfigureAwait(false) is null)
        {
            return PlanResult.Fail("REFERRAL_TENANT_NOT_FOUND", "کارگزاری معرف یا معرفی‌شده یافت نشد.");
        }

        if (await referrals.FindByReferredAsync(referred, cancellationToken).ConfigureAwait(false) is not null)
        {
            return PlanResult.Fail("REFERRAL_EXISTS", "برای این کارگزاری قبلاً معرف ثبت شده است.");
        }

        var now = timeProvider.GetUtcNow();
        await referrals
            .AddAsync(TenantReferral.Create(referrer, referred, now), cancellationToken)
            .ConfigureAwait(false);
        await audit.RecordAsync(
            new AuditEntry(
                "billing.referral_registered",
                $"کارگزاری {referrer} به‌عنوان معرف {referred} ثبت شد.",
                TenantCode: referred,
                ActorId: actorId,
                EntityType: "tenant_referral",
                EntityId: referred),
            cancellationToken).ConfigureAwait(false);
        return PlanResult.Ok();
    }

    public async Task ApplyAfterFirstPaymentAsync(
        string referredTenantCode,
        CancellationToken cancellationToken = default)
    {
        var referral = await referrals
            .FindByReferredAsync(referredTenantCode, cancellationToken)
            .ConfigureAwait(false);
        if (referral is null || referral.Status == ReferralStatus.Credited)
        {
            return;
        }

        var now = timeProvider.GetUtcNow();
        var referrerSubscription = await subscriptions
            .FindAsync(referral.ReferrerTenantCode, cancellationToken)
            .ConfigureAwait(false);
        var referredSubscription = await subscriptions
            .FindAsync(referral.ReferredTenantCode, cancellationToken)
            .ConfigureAwait(false);
        if (referrerSubscription is null || referredSubscription is null)
        {
            LogMissingSubscription(logger, referral.ReferrerTenantCode, referral.ReferredTenantCode);
            return;
        }

        referrerSubscription.GrantFreeMonth(now);
        referredSubscription.GrantFreeMonth(now);
        await subscriptions.UpsertAsync(referrerSubscription, cancellationToken).ConfigureAwait(false);
        await subscriptions.UpsertAsync(referredSubscription, cancellationToken).ConfigureAwait(false);

        referral.MarkCredited(now);
        await referrals.SaveAsync(referral, cancellationToken).ConfigureAwait(false);
        await audit.RecordAsync(
            new AuditEntry(
                "billing.referral_credited",
                $"یک ماه اعتبار معرفی برای {referral.ReferrerTenantCode} و {referral.ReferredTenantCode} اعمال شد.",
                TenantCode: referral.ReferredTenantCode,
                EntityType: "tenant_referral",
                EntityId: referral.Id.ToString()),
            cancellationToken).ConfigureAwait(false);

        await NotifyAdminsAsync(
            referral.ReferrerTenantCode,
            "اعتبار معرفی فعال شد",
            "یک ماه اعتبار به‌دلیل معرفی کارگزاری جدید به دوره اشتراک شما اضافه شد.",
            cancellationToken).ConfigureAwait(false);
        await NotifyAdminsAsync(
            referral.ReferredTenantCode,
            "اعتبار معرفی فعال شد",
            "یک ماه اعتبار به‌دلیل ثبت با معرف به دوره اشتراک شما اضافه شد.",
            cancellationToken).ConfigureAwait(false);
    }

    public Task<TenantReferral?> GetForTenantAsync(
        string referredTenantCode,
        CancellationToken cancellationToken = default) =>
        referrals.FindByReferredAsync(referredTenantCode, cancellationToken);

    private async Task NotifyAdminsAsync(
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
                "/admin/tenants",
                cancellationToken).ConfigureAwait(false);
        }
    }

    [LoggerMessage(EventId = 6220, Level = LogLevel.Warning, Message = "Referral credit skipped because subscription is missing for {Referrer} or {Referred}.")]
    private static partial void LogMissingSubscription(ILogger logger, string referrer, string referred);
}

using InsuHub.Application.Billing;
using InsuHub.Domain.Billing;
using InsuHub.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace InsuHub.Infrastructure.Persistence;

internal sealed class SubscriptionPlanConfiguration : IEntityTypeConfiguration<SubscriptionPlan>
{
    public void Configure(EntityTypeBuilder<SubscriptionPlan> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("subscription_plans");
        builder.HasKey(plan => plan.Code);
        builder.Property(plan => plan.Code).HasColumnName("code").HasMaxLength(40);
        builder.Property(plan => plan.Name).HasColumnName("name").HasMaxLength(120).IsRequired();
        builder.Property(plan => plan.MonthlyPrice).HasColumnName("monthly_price").IsRequired();
        builder.Property(plan => plan.AnnualPrice).HasColumnName("annual_price").IsRequired();
        builder.Property(plan => plan.MaxUsers).HasColumnName("max_users");
        builder.Property(plan => plan.MaxCasesPerMonth).HasColumnName("max_cases_per_month");
        builder.Property(plan => plan.OcrQuota).HasColumnName("ocr_quota");
        builder.Property(plan => plan.SmsQuota).HasColumnName("sms_quota");
        builder.Property(plan => plan.Modules).HasColumnName("modules").HasMaxLength(400).IsRequired();
        builder.Property(plan => plan.QuarterlyDiscountPercent)
            .HasColumnName("quarterly_discount_percent")
            .HasDefaultValue(5)
            .IsRequired();
        builder.Property(plan => plan.YearlyDiscountPercent)
            .HasColumnName("yearly_discount_percent")
            .HasDefaultValue(15)
            .IsRequired();
        builder.Property(plan => plan.IsActive).HasColumnName("is_active");
        builder.Property(plan => plan.CreatedAt).HasColumnName("created_at");
        builder.Property(plan => plan.UpdatedAt).HasColumnName("updated_at");

        builder.Ignore(plan => plan.HasPrice);
        builder.Ignore(plan => plan.ModuleList);
    }
}

internal sealed class TenantSubscriptionConfiguration : IEntityTypeConfiguration<TenantSubscription>
{
    public void Configure(EntityTypeBuilder<TenantSubscription> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("tenant_subscriptions", table => table.HasCheckConstraint(
            "ck_tenant_subscriptions_period",
            "billing_period IN ('monthly', 'quarterly', 'yearly')"));
        builder.HasKey(subscription => subscription.TenantCode);
        builder.Property(subscription => subscription.TenantCode)
            .HasColumnName("tenant_code")
            .HasMaxLength(50)
            .IsRequired();
        builder.Property(subscription => subscription.PlanCode)
            .HasColumnName("plan_code")
            .HasMaxLength(40)
            .IsRequired();
        builder.Property(subscription => subscription.BillingPeriod)
            .HasColumnName("billing_period")
            .HasMaxLength(20)
            .IsRequired();
        builder.Property(subscription => subscription.StartedAt).HasColumnName("started_at");
        builder.Property(subscription => subscription.UpdatedAt).HasColumnName("updated_at");
        builder.Property(subscription => subscription.ContractDiscountPercent)
            .HasColumnName("contract_discount_percent")
            .HasDefaultValue(0);
        builder.Property(subscription => subscription.TrialEndsAt).HasColumnName("trial_ends_at");
        builder.Property(subscription => subscription.AutoRenew)
            .HasColumnName("auto_renew")
            .HasDefaultValue(true);
        builder.Property(subscription => subscription.CurrentPeriodEnd).HasColumnName("current_period_end");
        builder.Property(subscription => subscription.FailedInvoiceCount)
            .HasColumnName("failed_invoice_count")
            .HasDefaultValue(0);
        builder.Property(subscription => subscription.SuspendedAt).HasColumnName("suspended_at");
        builder.Property(subscription => subscription.LastReminderAt).HasColumnName("last_reminder_at");
        builder.Property(subscription => subscription.ReminderStage).HasColumnName("reminder_stage");
        builder.Property(subscription => subscription.PendingProRataCredit)
            .HasColumnName("pending_prorata_credit")
            .HasDefaultValue(0L);
        builder.Ignore(subscription => subscription.IsSuspended);

        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(subscription => subscription.TenantCode)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<SubscriptionPlan>()
            .WithMany()
            .HasForeignKey(subscription => subscription.PlanCode)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class TenantReferralConfiguration : IEntityTypeConfiguration<TenantReferral>
{
    public void Configure(EntityTypeBuilder<TenantReferral> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("tenant_referrals");
        builder.HasKey(referral => referral.Id);
        builder.Property(referral => referral.Id).HasColumnName("id");
        builder.Property(referral => referral.ReferrerTenantCode)
            .HasColumnName("referrer_tenant_code")
            .HasMaxLength(50)
            .IsRequired();
        builder.Property(referral => referral.ReferredTenantCode)
            .HasColumnName("referred_tenant_code")
            .HasMaxLength(50)
            .IsRequired();
        builder.HasIndex(referral => referral.ReferredTenantCode).IsUnique();
        builder.Property(referral => referral.Status).HasColumnName("status").IsRequired();
        builder.Property(referral => referral.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(referral => referral.CreditedAt).HasColumnName("credited_at");

        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(referral => referral.ReferrerTenantCode)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(referral => referral.ReferredTenantCode)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class TenantConsumptionConfiguration : IEntityTypeConfiguration<TenantConsumption>
{
    public void Configure(EntityTypeBuilder<TenantConsumption> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("tenant_consumption", table => table.HasCheckConstraint(
            "ck_tenant_consumption_kind",
            "kind IN ('ocr', 'sms')"));
        builder.HasKey(item => new { item.TenantCode, item.Kind, item.Period });
        builder.Property(item => item.TenantCode)
            .HasColumnName("tenant_code")
            .HasMaxLength(50)
            .IsRequired();
        builder.Property(item => item.Kind)
            .HasColumnName("kind")
            .HasMaxLength(TenantConsumption.MaxKindLength)
            .IsRequired();
        builder.Property(item => item.Period)
            .HasColumnName("period")
            .HasMaxLength(TenantConsumption.PeriodLength)
            .IsRequired();
        builder.Property(item => item.Count).HasColumnName("count").IsRequired();
        builder.Property(item => item.UpdatedAt).HasColumnName("updated_at").IsRequired();

        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(item => item.TenantCode)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

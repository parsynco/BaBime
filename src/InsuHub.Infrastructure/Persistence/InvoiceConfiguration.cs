using InsuHub.Domain.Billing;
using InsuHub.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace InsuHub.Infrastructure.Persistence;

internal sealed class SubscriptionInvoiceConfiguration : IEntityTypeConfiguration<SubscriptionInvoice>
{
    public void Configure(EntityTypeBuilder<SubscriptionInvoice> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("tenant_invoices");
        builder.HasKey(invoice => invoice.Id);
        builder.Property(invoice => invoice.Id).HasColumnName("id");
        builder.Property(invoice => invoice.Number).HasColumnName("number");
        builder.Property(invoice => invoice.TenantCode)
            .HasColumnName("tenant_code")
            .HasMaxLength(50)
            .IsRequired();
        builder.Property(invoice => invoice.PlanCode)
            .HasColumnName("plan_code")
            .HasMaxLength(40)
            .IsRequired();
        builder.Property(invoice => invoice.PlanName)
            .HasColumnName("plan_name")
            .HasMaxLength(120)
            .IsRequired();
        builder.Property(invoice => invoice.BillingPeriod)
            .HasColumnName("billing_period")
            .HasMaxLength(20)
            .IsRequired();
        builder.Property(invoice => invoice.PeriodStart).HasColumnName("period_start");
        builder.Property(invoice => invoice.PeriodEnd).HasColumnName("period_end");
        builder.Property(invoice => invoice.VatPercent).HasColumnName("vat_percent");
        builder.Property(invoice => invoice.SubscriptionAmount).HasColumnName("subscription_amount");
        builder.Property(invoice => invoice.PeriodDiscount).HasColumnName("period_discount");
        builder.Property(invoice => invoice.ContractDiscount).HasColumnName("contract_discount").HasDefaultValue(0L);
        builder.Property(invoice => invoice.ConsumptionAmount).HasColumnName("consumption_amount");
        builder.Property(invoice => invoice.AddOnAmount).HasColumnName("add_on_amount");
        builder.Property(invoice => invoice.SetupFeeAmount).HasColumnName("setup_fee_amount").HasDefaultValue(0L);
        builder.Property(invoice => invoice.LoyaltyDiscount).HasColumnName("loyalty_discount").HasDefaultValue(0L);
        builder.Property(invoice => invoice.ProRataCredit).HasColumnName("prorata_credit").HasDefaultValue(0L);
        builder.Property(invoice => invoice.VatAmount).HasColumnName("vat_amount");
        builder.Property(invoice => invoice.TotalAmount).HasColumnName("total_amount");
        builder.Property(invoice => invoice.IssuedAt).HasColumnName("issued_at");
        builder.Property(invoice => invoice.DueAt).HasColumnName("due_at");
        builder.Property(invoice => invoice.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(20);
        builder.Property(invoice => invoice.PaidAt).HasColumnName("paid_at");
        builder.Property(invoice => invoice.FailedAt).HasColumnName("failed_at");
        builder.Property(invoice => invoice.FailureReason).HasColumnName("failure_reason").HasMaxLength(4096);

        builder.Ignore(invoice => invoice.InvoiceNo);
        builder.Ignore(invoice => invoice.Lines);

        builder.HasIndex(invoice => invoice.Number).IsUnique().HasDatabaseName("ux_tenant_invoices_number");
        builder.HasIndex(invoice => invoice.TenantCode).HasDatabaseName("ix_tenant_invoices_tenant_code");

        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(invoice => invoice.TenantCode)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

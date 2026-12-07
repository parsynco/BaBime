using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace InsuHub.Infrastructure.Persistence;

internal sealed class TenantOnboardingConfiguration : IEntityTypeConfiguration<TenantOnboardingRecord>
{
    public void Configure(EntityTypeBuilder<TenantOnboardingRecord> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("tenant_onboardings");
        builder.HasKey(row => row.TenantCode);
        builder.Property(row => row.TenantCode).HasColumnName("tenant_code").HasMaxLength(50);
        builder.Property(row => row.LegalName).HasColumnName("legal_name").HasMaxLength(4096);
        builder.Property(row => row.NationalId).HasColumnName("national_id").HasMaxLength(4096);
        builder.Property(row => row.SelectedCompanyCodes)
            .HasColumnName("selected_company_codes")
            .HasMaxLength(4096);
        builder.Property(row => row.SelectedRuleSetCode)
            .HasColumnName("selected_ruleset_code")
            .HasMaxLength(60);
        builder.Property(row => row.PlanCode).HasColumnName("plan_code").HasMaxLength(40);
        builder.Property(row => row.BillingPeriod).HasColumnName("billing_period").HasMaxLength(20);
        builder.Property(row => row.InvitedAdminEmail)
            .HasColumnName("invited_admin_email")
            .HasMaxLength(4096);
        builder.Property(row => row.SandboxTestNote).HasColumnName("sandbox_test_note").HasMaxLength(4096);
        builder.Property(row => row.T1CompletedAt).HasColumnName("t1_completed_at");
        builder.Property(row => row.T2CompletedAt).HasColumnName("t2_completed_at");
        builder.Property(row => row.T3CompletedAt).HasColumnName("t3_completed_at");
        builder.Property(row => row.T4CompletedAt).HasColumnName("t4_completed_at");
        builder.Property(row => row.T5CompletedAt).HasColumnName("t5_completed_at");
        builder.Property(row => row.T6CompletedAt).HasColumnName("t6_completed_at");
        builder.Property(row => row.T7CompletedAt).HasColumnName("t7_completed_at");
        builder.Property(row => row.T8CompletedAt).HasColumnName("t8_completed_at");
    }
}

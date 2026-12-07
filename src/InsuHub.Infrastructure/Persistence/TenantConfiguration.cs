using InsuHub.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace InsuHub.Infrastructure.Persistence;

internal sealed class TenantConfiguration : IEntityTypeConfiguration<Tenant>
{
    public void Configure(EntityTypeBuilder<Tenant> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("tenants", table => table.HasCheckConstraint(
            "ck_tenants_status",
            "status IN ('trial', 'active', 'suspended')"));
        builder.HasKey(tenant => tenant.Code);

        builder.Property(tenant => tenant.Code)
            .HasColumnName("code")
            .HasMaxLength(50)
            .IsRequired();

        builder.Property(tenant => tenant.Status)
            .HasColumnName("status")
            .HasConversion(
                status => status == TenantStatus.Trial ? "trial"
                    : status == TenantStatus.Active ? "active"
                    : "suspended",
                value => value == "trial" ? TenantStatus.Trial
                    : value == "active" ? TenantStatus.Active
                    : TenantStatus.Suspended)
            .HasMaxLength(20)
            .IsRequired();

        builder.Property(tenant => tenant.CustomDomain)
            .HasColumnName("custom_domain")
            .HasMaxLength(255);

        builder.Ignore(tenant => tenant.IsActive);

        builder.OwnsOne(tenant => tenant.Branding, branding =>
        {
            branding.ToTable("tenants");
            branding.WithOwner().HasForeignKey("TenantCode");

            branding.Property(item => item.DisplayName)
                .HasColumnName("branding_display_name")
                .HasMaxLength(4096)
                .IsRequired();

            branding.Property(item => item.PrimaryColor)
                .HasColumnName("branding_primary_color")
                .HasMaxLength(7)
                .IsRequired();

            branding.Property(item => item.SecondaryColor)
                .HasColumnName("branding_secondary_color")
                .HasMaxLength(7)
                .IsRequired();

            branding.Property(item => item.LogoUrl)
                .HasColumnName("branding_logo_url")
                .HasMaxLength(8192);

            branding.Property(item => item.SupportPhone)
                .HasColumnName("branding_support_phone")
                .HasMaxLength(4096);

            branding.HasData(
                new
                {
                    TenantCode = "demo-broker",
                    DisplayName = "کارگزاری نمونه InsuHub",
                    PrimaryColor = "#0F6F5C",
                    SecondaryColor = "#F2B544",
                    LogoUrl = (string?)null,
                    SupportPhone = "۰۲۱-۰۰۰۰۰۰۰۰",
                },
                new
                {
                    TenantCode = "alborz",
                    DisplayName = "کارگزاری البرز",
                    PrimaryColor = "#1D4ED8",
                    SecondaryColor = "#F59E0B",
                    LogoUrl = (string?)null,
                    SupportPhone = "۰۲۱-۰۰۰۰۰۰۰۱",
                },
                new
                {
                    TenantCode = "suspended-broker",
                    DisplayName = "کارگزاری غیرفعال",
                    PrimaryColor = "#6B7280",
                    SecondaryColor = "#9CA3AF",
                    LogoUrl = (string?)null,
                    SupportPhone = "۰۲۱-۰۰۰۰۰۰۰۲",
                });
        });

        builder.HasData(
            new
            {
                Code = "demo-broker",
                Status = TenantStatus.Active,
                CustomDomain = (string?)null,
            },
            new
            {
                Code = "alborz",
                Status = TenantStatus.Active,
                CustomDomain = (string?)null,
            },
            new
            {
                Code = "suspended-broker",
                Status = TenantStatus.Suspended,
                CustomDomain = (string?)null,
            });
    }
}

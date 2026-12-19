using InsuHub.Domain.Identity;
using InsuHub.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace InsuHub.Infrastructure.Persistence;

internal sealed class StaffUserConfiguration : IEntityTypeConfiguration<StaffUser>
{
    public void Configure(EntityTypeBuilder<StaffUser> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("users", table => table.HasCheckConstraint(
            "ck_users_status",
            "status IN ('invited', 'active', 'suspended')"));

        builder.HasKey(user => user.Id);
        builder.Property(user => user.Id).HasColumnName("id");
        builder.Property(user => user.TenantCode).HasColumnName("tenant_code").HasMaxLength(50);
        builder.Property(user => user.Email).HasColumnName("email").HasMaxLength(254).IsRequired();
        builder.Property(user => user.DisplayName)
            .HasColumnName("display_name")
            .HasMaxLength(4096)
            .IsRequired();
        builder.Property(user => user.PasswordHash)
            .HasColumnName("password_hash")
            .HasMaxLength(4096)
            .IsRequired();
        builder.Property(user => user.Role).HasColumnName("role").HasMaxLength(40).IsRequired();
        builder.Property(user => user.Status)
            .HasColumnName("status")
            .HasConversion(
                status => status == StaffUserStatus.Invited ? "invited"
                    : status == StaffUserStatus.Active ? "active"
                    : "suspended",
                value => value == "invited" ? StaffUserStatus.Invited
                    : value == "active" ? StaffUserStatus.Active
                    : StaffUserStatus.Suspended)
            .HasMaxLength(20)
            .IsRequired();
        builder.Property(user => user.LastLoginAt).HasColumnName("last_login_at");
        builder.Property(user => user.NationalCode).HasColumnName("national_code").HasMaxLength(20);
        builder.Property(user => user.TotpSecret)
            .HasColumnName("totp_secret")
            .HasMaxLength(4096)
            .HasDefaultValue(string.Empty);
        builder.Property(user => user.TotpEnabledAt).HasColumnName("totp_enabled_at");
        builder.Property(user => user.TotpRecoveryCodeHashes)
            .HasColumnName("totp_recovery_code_hashes")
            .HasMaxLength(8192)
            .HasDefaultValue(string.Empty);
        builder.Property(user => user.CreatedAt).HasColumnName("created_at");

        builder.Ignore(user => user.IsActive);
        builder.Ignore(user => user.IsTotpEnabled);

        builder.HasIndex(user => user.Email).IsUnique().HasDatabaseName("ux_users_email");
        builder.HasIndex(user => user.TenantCode).HasDatabaseName("ix_users_tenant_code");

        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(user => user.TenantCode)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

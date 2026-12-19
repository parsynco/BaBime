using InsuHub.Domain.Identity;
using InsuHub.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace InsuHub.Infrastructure.Persistence;

internal sealed class IssuerMembershipConfiguration : IEntityTypeConfiguration<IssuerMembership>
{
    public void Configure(EntityTypeBuilder<IssuerMembership> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("issuer_memberships");
        builder.HasKey(membership => membership.Id);

        builder.Property(membership => membership.Id).HasColumnName("id");

        builder.Property(membership => membership.UserId)
            .HasColumnName("user_id")
            .IsRequired();

        builder.Property(membership => membership.TenantCode)
            .HasColumnName("tenant_code")
            .HasMaxLength(50)
            .IsRequired();

        builder.Property(membership => membership.Status)
            .HasColumnName("status")
            .HasConversion(
                status => status == IssuerMembershipStatus.Active ? "active" : "suspended",
                value => value == "active" ? IssuerMembershipStatus.Active : IssuerMembershipStatus.Suspended)
            .HasMaxLength(20)
            .IsRequired();

        builder.Property(membership => membership.CreatedAt)
            .HasColumnName("created_at")
            .IsRequired();

        builder.HasIndex(membership => new { membership.UserId, membership.TenantCode }).IsUnique();

        builder.HasOne<StaffUser>()
            .WithMany()
            .HasForeignKey(membership => membership.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(membership => membership.TenantCode)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
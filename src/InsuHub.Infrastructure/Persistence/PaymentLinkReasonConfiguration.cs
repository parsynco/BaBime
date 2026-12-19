using InsuHub.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace InsuHub.Infrastructure.Persistence;

internal sealed class PaymentLinkReasonConfiguration : IEntityTypeConfiguration<PaymentLinkReason>
{
    public void Configure(EntityTypeBuilder<PaymentLinkReason> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("payment_link_reasons");
        builder.HasKey(reason => reason.Id);

        builder.Property(reason => reason.Id)
            .HasColumnName("id");

        builder.Property(reason => reason.TenantCode)
            .HasColumnName("tenant_code")
            .HasMaxLength(50)
            .IsRequired();

        builder.Property(reason => reason.Code)
            .HasColumnName("code")
            .HasMaxLength(60)
            .IsRequired();

        builder.Property(reason => reason.Label)
            .HasColumnName("label")
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(reason => reason.Active)
            .HasColumnName("active")
            .IsRequired();

        builder.Property(reason => reason.CreatedAt)
            .HasColumnName("created_at")
            .IsRequired();

        builder.Property(reason => reason.UpdatedAt)
            .HasColumnName("updated_at")
            .IsRequired();

        builder.HasIndex(reason => new { reason.TenantCode, reason.Code }).IsUnique();

        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(reason => reason.TenantCode)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
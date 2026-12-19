using InsuHub.Domain.Orders;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace InsuHub.Infrastructure.Persistence;

internal sealed class OrderTransitionConfiguration : IEntityTypeConfiguration<OrderTransition>
{
    public void Configure(EntityTypeBuilder<OrderTransition> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("order_transitions");
        builder.HasKey(item => item.Id);

        builder.Property(item => item.Id).HasColumnName("id");
        builder.Property(item => item.OrderId).HasColumnName("order_id").HasMaxLength(100).IsRequired();
        builder.Property(item => item.TenantCode).HasColumnName("tenant_code").HasMaxLength(50).IsRequired();
        builder.Property(item => item.FromStatus).HasColumnName("from_status").HasMaxLength(60).IsRequired();
        builder.Property(item => item.ToStatus).HasColumnName("to_status").HasMaxLength(60).IsRequired();
        builder.Property(item => item.ByUserId).HasColumnName("by_user_id");
        builder.Property(item => item.ByRole).HasColumnName("by_role").HasMaxLength(60);
        builder.Property(item => item.Type).HasColumnName("type").HasMaxLength(40).IsRequired();
        builder.Property(item => item.ReasonCode).HasColumnName("reason_code").HasMaxLength(100);
        builder.Property(item => item.Comment).HasColumnName("comment").HasMaxLength(2000);
        builder.Property(item => item.FromIssuerId).HasColumnName("from_issuer_id");
        builder.Property(item => item.ToIssuerId).HasColumnName("to_issuer_id");
        builder.Property(item => item.At).HasColumnName("at").IsRequired();

        builder.HasIndex(item => new { item.TenantCode, item.OrderId, item.At });

        builder.HasOne<Domain.Tenancy.Tenant>()
            .WithMany()
            .HasForeignKey(item => item.TenantCode)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
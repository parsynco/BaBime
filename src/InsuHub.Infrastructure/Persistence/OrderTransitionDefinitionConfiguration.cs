using InsuHub.Domain.Orders;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace InsuHub.Infrastructure.Persistence;

internal sealed class OrderTransitionDefinitionConfiguration : IEntityTypeConfiguration<OrderTransitionDefinition>
{
    public void Configure(EntityTypeBuilder<OrderTransitionDefinition> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("order_transition_definitions");
        builder.HasKey(item => item.Id);

        builder.Property(item => item.Id).HasColumnName("id");
        builder.Property(item => item.TenantCode).HasColumnName("tenant_code").HasMaxLength(50).IsRequired();
        builder.Property(item => item.FromCode).HasColumnName("from_code").HasMaxLength(60).IsRequired();
        builder.Property(item => item.ToCode).HasColumnName("to_code").HasMaxLength(60).IsRequired();
        builder.Property(item => item.AllowedRoles).HasColumnName("allowed_roles").HasMaxLength(500).IsRequired();
        builder.Property(item => item.RequiresReason).HasColumnName("requires_reason").IsRequired();
        builder.Property(item => item.RequiresComment).HasColumnName("requires_comment").IsRequired();

        builder.HasIndex(item => new { item.TenantCode, item.FromCode, item.ToCode }).IsUnique();

        builder.HasOne<Domain.Tenancy.Tenant>()
            .WithMany()
            .HasForeignKey(item => item.TenantCode)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
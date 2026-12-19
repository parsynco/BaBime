using InsuHub.Domain.Orders;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace InsuHub.Infrastructure.Persistence;

internal sealed class OrderStatusDefinitionConfiguration : IEntityTypeConfiguration<OrderStatusDefinition>
{
    public void Configure(EntityTypeBuilder<OrderStatusDefinition> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("order_status_definitions");
        builder.HasKey(item => item.Id);

        builder.Property(item => item.Id).HasColumnName("id");
        builder.Property(item => item.TenantCode).HasColumnName("tenant_code").HasMaxLength(50).IsRequired();
        builder.Property(item => item.Code).HasColumnName("code").HasMaxLength(60).IsRequired();
        builder.Property(item => item.Label).HasColumnName("label").HasMaxLength(200).IsRequired();
        builder.Property(item => item.IsTerminal).HasColumnName("is_terminal").IsRequired();
        builder.Property(item => item.SortOrder).HasColumnName("sort_order").IsRequired();

        builder.HasIndex(item => new { item.TenantCode, item.Code }).IsUnique();

        builder.HasOne<Domain.Tenancy.Tenant>()
            .WithMany()
            .HasForeignKey(item => item.TenantCode)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
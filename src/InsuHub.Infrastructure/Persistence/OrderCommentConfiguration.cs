using InsuHub.Domain.Orders;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace InsuHub.Infrastructure.Persistence;

internal sealed class OrderCommentConfiguration : IEntityTypeConfiguration<OrderComment>
{
    public void Configure(EntityTypeBuilder<OrderComment> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("order_comments");
        builder.HasKey(item => item.Id);

        builder.Property(item => item.Id).HasColumnName("id");
        builder.Property(item => item.OrderId).HasColumnName("order_id").HasMaxLength(100).IsRequired();
        builder.Property(item => item.TenantCode).HasColumnName("tenant_code").HasMaxLength(50).IsRequired();
        builder.Property(item => item.AuthorUserId).HasColumnName("author_user_id");
        builder.Property(item => item.AuthorRole).HasColumnName("author_role").HasMaxLength(60);
        builder.Property(item => item.Type).HasColumnName("type").HasMaxLength(20).IsRequired();
        builder.Property(item => item.Body).HasColumnName("body").IsRequired();
        builder.Property(item => item.At).HasColumnName("at").IsRequired();

        builder.HasIndex(item => new { item.TenantCode, item.OrderId, item.At });

        builder.HasOne<Domain.Tenancy.Tenant>()
            .WithMany()
            .HasForeignKey(item => item.TenantCode)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
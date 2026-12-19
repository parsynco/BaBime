using InsuHub.Domain.Orders;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace InsuHub.Infrastructure.Persistence;

internal sealed class OrderDocumentConfiguration : IEntityTypeConfiguration<OrderDocument>
{
    public void Configure(EntityTypeBuilder<OrderDocument> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("order_documents");
        builder.HasKey(item => item.Id);

        builder.Property(item => item.Id).HasColumnName("id");
        builder.Property(item => item.OrderId).HasColumnName("order_id").HasMaxLength(100).IsRequired();
        builder.Property(item => item.TenantCode).HasColumnName("tenant_code").HasMaxLength(50).IsRequired();
        builder.Property(item => item.UploadedBy).HasColumnName("uploaded_by");
        builder.Property(item => item.UploadedByRole).HasColumnName("uploaded_by_role").HasMaxLength(60);
        builder.Property(item => item.FileUrl).HasColumnName("file_url").IsRequired();
        builder.Property(item => item.At).HasColumnName("at").IsRequired();

        builder.HasIndex(item => new { item.TenantCode, item.OrderId, item.At });

        builder.HasOne<Domain.Tenancy.Tenant>()
            .WithMany()
            .HasForeignKey(item => item.TenantCode)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
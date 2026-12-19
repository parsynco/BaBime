using InsuHub.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace InsuHub.Infrastructure.Persistence;

internal sealed class TenantConfigConfiguration : IEntityTypeConfiguration<TenantConfig>
{
    public void Configure(EntityTypeBuilder<TenantConfig> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("tenant_configs");
        builder.HasKey(config => new { config.TenantCode, config.Key });

        builder.Property(config => config.TenantCode)
            .HasColumnName("tenant_code")
            .HasMaxLength(50)
            .IsRequired();

        builder.Property(config => config.Key)
            .HasColumnName("key")
            .HasMaxLength(120)
            .IsRequired();

        builder.Property(config => config.ValueJson)
            .HasColumnName("value_json")
            .IsRequired();

        builder.Property(config => config.UpdatedAt)
            .HasColumnName("updated_at")
            .IsRequired();

        builder.Property(config => config.UpdatedBy)
            .HasColumnName("updated_by")
            .HasMaxLength(254);

        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(config => config.TenantCode)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
using InsuHub.Domain.Orders;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace InsuHub.Infrastructure.Persistence;

internal sealed class SupportPoolConfiguration : IEntityTypeConfiguration<SupportPool>
{
    public void Configure(EntityTypeBuilder<SupportPool> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.ToTable("support_pools");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Id).HasColumnName("id");
        builder.Property(item => item.TenantCode).HasColumnName("tenant_code").HasMaxLength(50).IsRequired();
        builder.Property(item => item.Name).HasColumnName("name").HasMaxLength(200).IsRequired();
        builder.Property(item => item.IsDefault).HasColumnName("is_default").IsRequired();
        builder.Property(item => item.RulesJson).HasColumnName("rules_json");
        builder.Property(item => item.Priority).HasColumnName("priority").IsRequired();
        builder.HasIndex(item => new { item.TenantCode, item.Name });
        builder.HasOne<Domain.Tenancy.Tenant>().WithMany().HasForeignKey(item => item.TenantCode).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class PoolMemberConfiguration : IEntityTypeConfiguration<PoolMember>
{
    public void Configure(EntityTypeBuilder<PoolMember> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.ToTable("pool_members");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Id).HasColumnName("id");
        builder.Property(item => item.PoolId).HasColumnName("pool_id").IsRequired();
        builder.Property(item => item.SupportUserId).HasColumnName("support_user_id").IsRequired();
        builder.HasIndex(item => new { item.PoolId, item.SupportUserId }).IsUnique();
        builder.HasOne<SupportPool>().WithMany().HasForeignKey(item => item.PoolId).OnDelete(DeleteBehavior.Cascade);
    }
}
using InsuHub.Domain.Orders;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace InsuHub.Infrastructure.Persistence;

internal sealed class PriceProposalConfiguration : IEntityTypeConfiguration<PriceProposal>
{
    public void Configure(EntityTypeBuilder<PriceProposal> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.ToTable("price_proposals");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Id).HasColumnName("id");
        builder.Property(item => item.TenantCode).HasColumnName("tenant_code").HasMaxLength(50).IsRequired();
        builder.Property(item => item.OrderId).HasColumnName("order_id").HasMaxLength(100).IsRequired();
        builder.Property(item => item.Amount).HasColumnName("amount").IsRequired();
        builder.Property(item => item.Reason).HasColumnName("reason").HasMaxLength(1000).IsRequired();
        builder.Property(item => item.Status).HasColumnName("status").HasMaxLength(30).IsRequired();
        builder.Property(item => item.CreatedByUserId).HasColumnName("created_by_user_id");
        builder.Property(item => item.CreatedByRole).HasColumnName("created_by_role").HasMaxLength(60);
        builder.Property(item => item.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(item => item.ResolvedAt).HasColumnName("resolved_at");
        builder.HasIndex(item => new { item.TenantCode, item.OrderId, item.CreatedAt });
        builder.HasOne<Domain.Tenancy.Tenant>().WithMany().HasForeignKey(item => item.TenantCode).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class PaymentLinkConfiguration : IEntityTypeConfiguration<PaymentLink>
{
    public void Configure(EntityTypeBuilder<PaymentLink> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.ToTable("payment_links");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Id).HasColumnName("id");
        builder.Property(item => item.TenantCode).HasColumnName("tenant_code").HasMaxLength(50).IsRequired();
        builder.Property(item => item.OrderId).HasColumnName("order_id").HasMaxLength(100).IsRequired();
        builder.Property(item => item.ProposalId).HasColumnName("proposal_id");
        builder.Property(item => item.Amount).HasColumnName("amount").IsRequired();
        builder.Property(item => item.ReasonId).HasColumnName("reason_id").IsRequired();
        builder.Property(item => item.ReasonCode).HasColumnName("reason_code").HasMaxLength(100);
        builder.Property(item => item.TokenHash).HasColumnName("token_hash").HasMaxLength(200).IsRequired();
        builder.Property(item => item.Status).HasColumnName("status").HasMaxLength(30).IsRequired();
        builder.Property(item => item.ExpiresAt).HasColumnName("expires_at").IsRequired();
        builder.Property(item => item.ResendCount).HasColumnName("resend_count").IsRequired();
        builder.Property(item => item.CreatedByUserId).HasColumnName("created_by_user_id");
        builder.Property(item => item.CreatedByRole).HasColumnName("created_by_role").HasMaxLength(60);
        builder.Property(item => item.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.HasIndex(item => new { item.TenantCode, item.TokenHash });
        builder.HasOne<Domain.Tenancy.Tenant>().WithMany().HasForeignKey(item => item.TenantCode).OnDelete(DeleteBehavior.Cascade);
    }
}
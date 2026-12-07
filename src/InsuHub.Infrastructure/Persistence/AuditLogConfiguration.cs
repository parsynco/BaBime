using InsuHub.Domain.Auditing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace InsuHub.Infrastructure.Persistence;

internal sealed class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("audit_logs");
        builder.HasKey(log => log.Id);
        builder.Property(log => log.Id).HasColumnName("id");
        builder.Property(log => log.TenantCode).HasColumnName("tenant_code").HasMaxLength(50);
        builder.Property(log => log.ActorId).HasColumnName("actor_id");
        builder.Property(log => log.ActorEmail).HasColumnName("actor_email").HasMaxLength(4096);
        builder.Property(log => log.Action).HasColumnName("action").HasMaxLength(100).IsRequired();
        builder.Property(log => log.EntityType)
            .HasColumnName("entity_type")
            .HasMaxLength(100);
        builder.Property(log => log.EntityId).HasColumnName("entity_id").HasMaxLength(100);
        builder.Property(log => log.Summary)
            .HasColumnName("summary")
            .HasMaxLength(8192)
            .IsRequired();
        builder.Property(log => log.IpAddress).HasColumnName("ip_address").HasMaxLength(4096);
        builder.Property(log => log.CreatedAt).HasColumnName("created_at");

        builder.HasIndex(log => new { log.TenantCode, log.CreatedAt })
            .HasDatabaseName("ix_audit_logs_tenant_created");
        builder.HasIndex(log => new { log.EntityType, log.EntityId })
            .HasDatabaseName("ix_audit_logs_entity");
        builder.HasIndex(log => log.CreatedAt).HasDatabaseName("ix_audit_logs_created");
    }
}

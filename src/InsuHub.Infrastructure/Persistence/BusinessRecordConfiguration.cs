using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace InsuHub.Infrastructure.Persistence;

public sealed class AggregateRecordConfiguration : IEntityTypeConfiguration<AggregateRecord>
{
    public void Configure(EntityTypeBuilder<AggregateRecord> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("business_records");
        builder.HasKey(record => new { record.TenantCode, record.RecordType, record.RecordId });

        builder.Property(record => record.TenantCode).HasMaxLength(40);
        builder.Property(record => record.RecordType).HasMaxLength(40);
        builder.Property(record => record.Status).HasMaxLength(40);
        builder.Property(record => record.Scope).HasMaxLength(80);
        builder.Property(record => record.NaturalKey).HasMaxLength(200);
        builder.Property(record => record.LookupKey).HasMaxLength(200);

        builder.HasIndex(record => new { record.TenantCode, record.RecordType, record.LookupKey })
            .HasDatabaseName("ix_business_records_lookup");

        builder.HasIndex(record => new { record.TenantCode, record.RecordType, record.OwnerId, record.CreatedAt })
            .HasDatabaseName("ix_business_records_owner");

        builder.HasIndex(record => new { record.TenantCode, record.RecordType, record.ParentId })
            .HasDatabaseName("ix_business_records_parent");

        builder.HasIndex(record => new { record.TenantCode, record.RecordType, record.Status, record.UpdatedAt })
            .HasDatabaseName("ix_business_records_status");

        // Natural keys are unique inside a tenant+type+scope. NULL values stay distinct on both
        // PostgreSQL and SQLite, so records without a natural key are not constrained.
        builder.HasIndex(record => new { record.TenantCode, record.RecordType, record.Scope, record.NaturalKey })
            .IsUnique()
            .HasDatabaseName("ux_business_records_natural_key");
    }
}

public sealed class BackgroundJobConfiguration : IEntityTypeConfiguration<BackgroundJobRecord>
{
    public void Configure(EntityTypeBuilder<BackgroundJobRecord> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("background_jobs");
        builder.HasKey(job => job.Id);
        builder.Property(job => job.JobType).HasMaxLength(60);
        builder.Property(job => job.Status).HasMaxLength(20);
        builder.Property(job => job.TenantCode).HasMaxLength(40);
        builder.Property(job => job.DedupeKey).HasMaxLength(200);

        builder.HasIndex(job => new { job.Status, job.NextAttemptAt })
            .HasDatabaseName("ix_background_jobs_due");

        builder.HasIndex(job => job.DedupeKey)
            .IsUnique()
            .HasDatabaseName("ux_background_jobs_dedupe");
    }
}

public sealed class BusinessCounterConfiguration : IEntityTypeConfiguration<BusinessCounter>
{
    public void Configure(EntityTypeBuilder<BusinessCounter> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("business_counters");
        builder.HasKey(counter => new { counter.TenantCode, counter.Name });
        builder.Property(counter => counter.TenantCode).HasMaxLength(40);
        builder.Property(counter => counter.Name).HasMaxLength(60);
        builder.Property(counter => counter.Value).IsConcurrencyToken();
    }
}

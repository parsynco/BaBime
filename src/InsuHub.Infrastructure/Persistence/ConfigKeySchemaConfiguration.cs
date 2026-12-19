using InsuHub.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace InsuHub.Infrastructure.Persistence;

internal sealed class ConfigKeySchemaConfiguration : IEntityTypeConfiguration<ConfigKeySchema>
{
    public void Configure(EntityTypeBuilder<ConfigKeySchema> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("config_key_schemas");
        builder.HasKey(schema => schema.Key);

        builder.Property(schema => schema.Key)
            .HasColumnName("key")
            .HasMaxLength(120)
            .IsRequired();

        builder.Property(schema => schema.ValueType)
            .HasColumnName("value_type")
            .HasMaxLength(20)
            .IsRequired();

        builder.Property(schema => schema.ConstraintsJson)
            .HasColumnName("constraints_json");

        builder.Property(schema => schema.DefaultValueJson)
            .HasColumnName("default_value_json")
            .IsRequired();

        builder.HasData(
            new ConfigKeySchema { Key = "payment_link.max_resend", ValueType = "int", ConstraintsJson = "{\"min\":0,\"max\":100}", DefaultValueJson = "3" },
            new ConfigKeySchema { Key = "payment_link.expiry_seconds", ValueType = "int", ConstraintsJson = "{\"min\":60,\"max\":86400}", DefaultValueJson = "3600" },
            new ConfigKeySchema { Key = "reassign_issuer.allowed_statuses", ValueType = "json", ConstraintsJson = null, DefaultValueJson = "[]" },
            new ConfigKeySchema { Key = "accountant.seller_info_mode", ValueType = "string", ConstraintsJson = "{\"allowed\":[\"snapshot\",\"full\"]}", DefaultValueJson = "\"snapshot\"" },
            new ConfigKeySchema { Key = "support_pool.default_rule", ValueType = "json", ConstraintsJson = null, DefaultValueJson = "{}" },
            new ConfigKeySchema { Key = "support_payment_link.reason_types", ValueType = "json", ConstraintsJson = null, DefaultValueJson = "[]" },
            new ConfigKeySchema { Key = "payment.leg1_source_account_required", ValueType = "bool", ConstraintsJson = null, DefaultValueJson = "false" },
            new ConfigKeySchema { Key = "default_seller_id", ValueType = "string", ConstraintsJson = null, DefaultValueJson = "null" });
    }
}
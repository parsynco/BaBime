using InsuHub.Domain.Pricing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace InsuHub.Infrastructure.Persistence;

internal sealed class InsuranceCompanyConfiguration : IEntityTypeConfiguration<InsuranceCompany>
{
    public void Configure(EntityTypeBuilder<InsuranceCompany> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("insurance_companies");
        builder.HasKey(company => company.Code);
        builder.Property(company => company.Code).HasColumnName("code").HasMaxLength(40);
        builder.Property(company => company.Name).HasColumnName("name").HasMaxLength(200).IsRequired();
        builder.Property(company => company.Products).HasColumnName("products").HasMaxLength(200).IsRequired();
        builder.Property(company => company.LogoUrl).HasColumnName("logo_url").HasMaxLength(500);
        builder.Property(company => company.ImageLogoUrl).HasColumnName("image_logo_url").HasMaxLength(500);
        builder.Property(company => company.InsuranceTypes).HasColumnName("insurance_types").HasMaxLength(500);
        builder.Property(company => company.FoundedYear).HasColumnName("founded_year");
        builder.Property(company => company.BranchCount).HasColumnName("branch_count");
        builder.Property(company => company.UserStars).HasColumnName("user_stars");
        builder.Property(company => company.IsActive).HasColumnName("is_active");
        builder.Property(company => company.IsDeleted).HasColumnName("is_deleted");
        builder.Property(company => company.DeletedAt).HasColumnName("deleted_at");
        builder.Property(company => company.CreatedAt).HasColumnName("created_at");
        builder.Property(company => company.UpdatedAt).HasColumnName("updated_at");

        builder.Ignore(company => company.ProductList);
        builder.Ignore(company => company.InsuranceTypeList);
    }
}

internal sealed class TariffConfiguration : IEntityTypeConfiguration<Tariff>
{
    public void Configure(EntityTypeBuilder<Tariff> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("tariffs");
        builder.HasKey(tariff => tariff.Id);
        builder.Property(tariff => tariff.Id).HasColumnName("id");
        builder.Property(tariff => tariff.CompanyCode).HasColumnName("company_code").HasMaxLength(40);
        builder.Property(tariff => tariff.ProductCode).HasColumnName("product_code").HasMaxLength(40);
        builder.Property(tariff => tariff.Year).HasColumnName("year");
        builder.Property(tariff => tariff.Version).HasColumnName("version");
        builder.Property(tariff => tariff.PremiumBase).HasColumnName("premium_base");
        builder.Property(tariff => tariff.MaxDiscountPercent)
            .HasColumnName("max_discount_percent")
            .HasPrecision(5, 2);
        builder.Property(tariff => tariff.CommissionPercent)
            .HasColumnName("commission_percent")
            .HasPrecision(5, 2);
        builder.Property(tariff => tariff.EffectiveFrom).HasColumnName("effective_from");
        builder.Property(tariff => tariff.IsActive).HasColumnName("is_active");
        builder.Property(tariff => tariff.CreatedAt).HasColumnName("created_at");

        builder.HasIndex(tariff => new { tariff.CompanyCode, tariff.ProductCode, tariff.Year, tariff.Version })
            .IsUnique()
            .HasDatabaseName("ux_tariffs_company_product_year_version");
        builder.HasIndex(tariff => new { tariff.CompanyCode, tariff.ProductCode, tariff.Year, tariff.IsActive })
            .HasDatabaseName("ix_tariffs_active");

        builder.HasOne<InsuranceCompany>()
            .WithMany()
            .HasForeignKey(tariff => tariff.CompanyCode)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class RuleSetVersionConfiguration : IEntityTypeConfiguration<RuleSetVersion>
{
    public void Configure(EntityTypeBuilder<RuleSetVersion> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("ruleset_versions");
        builder.HasKey(version => new { version.Code, version.Version });
        builder.Property(version => version.Code).HasColumnName("code").HasMaxLength(60);
        builder.Property(version => version.Version).HasColumnName("version");
        builder.Property(version => version.RoundingUnit).HasColumnName("rounding_unit");
        builder.Property(version => version.MaxDiscountPercent)
            .HasColumnName("max_discount_percent")
            .HasPrecision(5, 2);
        builder.Property(version => version.DefaultLeviesAmount).HasColumnName("default_levies_amount");
        builder.Property(version => version.IsActive).HasColumnName("is_active");
        builder.Property(version => version.CreatedAt).HasColumnName("created_at");

        builder.HasIndex(version => new { version.Code, version.IsActive })
            .HasDatabaseName("ix_ruleset_versions_active");
    }
}

internal sealed class InsuranceTypeConfiguration : IEntityTypeConfiguration<InsuranceType>
{
    public void Configure(EntityTypeBuilder<InsuranceType> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("insurance_types");
        builder.HasKey(type => type.Code);
        builder.Property(type => type.Code).HasColumnName("code").HasMaxLength(40);
        builder.Property(type => type.Name).HasColumnName("name").HasMaxLength(200).IsRequired();
        builder.Property(type => type.IsActive).HasColumnName("is_active");
        builder.Property(type => type.CreatedAt).HasColumnName("created_at");
        builder.Property(type => type.UpdatedAt).HasColumnName("updated_at");
    }
}

internal sealed class InsuranceCompanyRuleConfiguration : IEntityTypeConfiguration<InsuranceCompanyRule>
{
    public void Configure(EntityTypeBuilder<InsuranceCompanyRule> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("insurance_company_rules");
        builder.HasKey(rule => rule.Id);
        builder.Property(rule => rule.Id).HasColumnName("id");
        builder.Property(rule => rule.CompanyCode).HasColumnName("company_code").HasMaxLength(40).IsRequired();
        builder.Property(rule => rule.InsuranceTypeCode).HasColumnName("insurance_type_code").HasMaxLength(40).IsRequired();
        builder.Property(rule => rule.RuleCode).HasColumnName("rule_code").HasMaxLength(60).IsRequired();
        builder.Property(rule => rule.Name).HasColumnName("name").HasMaxLength(200).IsRequired();
        builder.Property(rule => rule.Description).HasColumnName("description").HasMaxLength(2000);
        builder.Property(rule => rule.Version).HasColumnName("version");
        builder.Property(rule => rule.FormulaCode).HasColumnName("formula_code").HasMaxLength(60).IsRequired();
        builder.Property(rule => rule.ParametersJson).HasColumnName("parameters_json").HasMaxLength(8000).IsRequired();
        builder.Property(rule => rule.CoefficientVectorJson).HasColumnName("coefficient_vector_json").HasMaxLength(4000);
        builder.Property(rule => rule.PremiumBase).HasColumnName("premium_base");
        builder.Property(rule => rule.MaxDiscountPercent).HasColumnName("max_discount_percent").HasPrecision(5, 2);
        builder.Property(rule => rule.CommissionPercent).HasColumnName("commission_percent").HasPrecision(5, 2);
        builder.Property(rule => rule.DefaultLeviesAmount).HasColumnName("default_levies_amount");
        builder.Property(rule => rule.EffectiveFrom).HasColumnName("effective_from");
        builder.Property(rule => rule.EffectiveTo).HasColumnName("effective_to");
        builder.Property(rule => rule.IsActive).HasColumnName("is_active");
        builder.Property(rule => rule.IsDeleted).HasColumnName("is_deleted");
        builder.Property(rule => rule.DeletedAt).HasColumnName("deleted_at");
        builder.Property(rule => rule.CreatedAt).HasColumnName("created_at");
        builder.Property(rule => rule.UpdatedAt).HasColumnName("updated_at");

        builder.HasIndex(rule => new { rule.CompanyCode, rule.InsuranceTypeCode, rule.RuleCode, rule.Version })
            .IsUnique()
            .HasDatabaseName("ux_insurance_company_rules_key");
        builder.HasIndex(rule => new { rule.CompanyCode, rule.InsuranceTypeCode, rule.IsActive })
            .HasDatabaseName("ix_insurance_company_rules_active");

        builder.HasOne<InsuranceCompany>()
            .WithMany()
            .HasForeignKey(rule => rule.CompanyCode)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<InsuranceType>()
            .WithMany()
            .HasForeignKey(rule => rule.InsuranceTypeCode)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

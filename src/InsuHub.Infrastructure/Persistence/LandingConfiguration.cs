using InsuHub.Domain.Landing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace InsuHub.Infrastructure.Persistence;

internal sealed class LandingContentBlockConfiguration : IEntityTypeConfiguration<LandingContentBlock>
{
    public void Configure(EntityTypeBuilder<LandingContentBlock> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("landing_content_blocks");
        builder.HasKey(block => block.Id);
        builder.Property(block => block.Id).HasColumnName("id");
        builder.Property(block => block.Key).HasColumnName("key").HasMaxLength(80).IsRequired();
        builder.HasIndex(block => block.Key).IsUnique();
        builder.Property(block => block.Title).HasColumnName("title").HasMaxLength(200).IsRequired();
        builder.Property(block => block.Body).HasColumnName("body").IsRequired();
        builder.Property(block => block.IsPublished).HasColumnName("is_published").IsRequired();
        builder.Property(block => block.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(block => block.UpdatedAt).HasColumnName("updated_at").IsRequired();
    }
}

internal sealed class LandingLeadConfiguration : IEntityTypeConfiguration<LandingLead>
{
    public void Configure(EntityTypeBuilder<LandingLead> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("landing_leads");
        builder.HasKey(lead => lead.Id);
        builder.Property(lead => lead.Id).HasColumnName("id");
        builder.Property(lead => lead.Type).HasColumnName("type").HasMaxLength(40).IsRequired();
        builder.Property(lead => lead.Name).HasColumnName("name").HasMaxLength(200).IsRequired();
        builder.Property(lead => lead.Company).HasColumnName("company").HasMaxLength(200);
        builder.Property(lead => lead.Email).HasColumnName("email").HasMaxLength(200).IsRequired();
        builder.Property(lead => lead.Phone).HasColumnName("phone").HasMaxLength(60);
        builder.Property(lead => lead.Message).HasColumnName("message");
        builder.Property(lead => lead.CreatedAt).HasColumnName("created_at").IsRequired();
    }
}

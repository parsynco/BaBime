using InsuHub.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace InsuHub.Infrastructure.Persistence;

internal sealed class StaffInvitationConfiguration : IEntityTypeConfiguration<StaffInvitation>
{
    public void Configure(EntityTypeBuilder<StaffInvitation> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("staff_invitations");

        builder.HasKey(invitation => invitation.Id);
        builder.Property(invitation => invitation.Id).HasColumnName("id");
        builder.Property(invitation => invitation.UserId).HasColumnName("user_id");
        builder.Property(invitation => invitation.TenantCode)
            .HasColumnName("tenant_code")
            .HasMaxLength(50)
            .IsRequired();
        builder.Property(invitation => invitation.TokenHash)
            .HasColumnName("token_hash")
            .HasMaxLength(64)
            .IsFixedLength()
            .IsRequired();
        builder.Property(invitation => invitation.ExpiresAt).HasColumnName("expires_at");
        builder.Property(invitation => invitation.CreatedAt).HasColumnName("created_at");

        //.
        builder.HasIndex(invitation => invitation.UserId)
            .IsUnique()
            .HasDatabaseName("ux_staff_invitations_user_id");
        builder.HasIndex(invitation => invitation.TokenHash)
            .IsUnique()
            .HasDatabaseName("ux_staff_invitations_token_hash");

        builder.HasOne<StaffUser>()
            .WithMany()
            .HasForeignKey(invitation => invitation.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

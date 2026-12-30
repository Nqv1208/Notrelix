using Notrelix.Domain.Workspaces.Workspaces;

namespace Notrelix.Infrastructure.Data.Configurations.Workspaces;

public class WorkspaceConfiguration : IEntityTypeConfiguration<Workspace>
{
    public void Configure(EntityTypeBuilder<Workspace> builder)
    {
        builder.ToTable("workspaces", DbSchemas.Workspace);

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");

        builder.Property(x => x.Name).HasColumnName("name").IsRequired().HasMaxLength(256);
        builder.Property(x => x.Slug).HasColumnName("slug").IsRequired().HasMaxLength(128);
        builder.Property(x => x.Description).HasColumnName("description").HasMaxLength(1024);
        builder.Property(x => x.Status).HasColumnName("status").HasConversion<string>().IsRequired().HasMaxLength(50);
        builder.Property(x => x.IsPersonal).HasColumnName("is_personal");
        builder.Property(x => x.AccountId).HasColumnName("account_id").IsRequired();

        builder.OwnsOne(x => x.Settings, settings =>
        {
            settings.Property(s => s.AllowPublicSharing).HasColumnName("settings_allow_public_sharing").HasDefaultValue(false).ValueGeneratedNever();
            settings.Property(s => s.EnforceMfa).HasColumnName("settings_enforce_mfa").HasDefaultValue(false).ValueGeneratedNever();
            settings.Property(s => s.AllowGuestInvites).HasColumnName("settings_allow_guest_invites").HasDefaultValue(false).ValueGeneratedNever();
            settings.Property(s => s.DefaultMemberRole).HasColumnName("settings_default_member_role").HasConversion<string>().IsRequired().HasMaxLength(50);
            settings.Property(s => s.InvitationExpiryDays).HasColumnName("settings_invitation_expiry_days");
            settings.Property(s => s.GuestDefaultExpiryDays).HasColumnName("settings_guest_default_expiry_days");
            settings.Property(s => s.PublicSharingChangedAt).HasColumnName("settings_public_sharing_changed_at");
            settings.Property(s => s.Size).HasColumnName("settings_size").HasMaxLength(16);
            settings.Property(s => s.Language).HasColumnName("settings_language").HasMaxLength(8);
            settings.Property(s => s.TimeZone).HasColumnName("settings_time_zone").HasMaxLength(64);
            settings.Property(s => s.WeekStart).HasColumnName("settings_week_start").HasMaxLength(8);
            settings.Property(s => s.ApiTokenMaxLifetimeDays).HasColumnName("settings_api_token_max_lifetime_days");
        });

        builder.Ignore(x => x.IsDeleted);
        builder.Property(x => x.DeletedAt).HasColumnName("deleted_at");
        builder.Property(x => x.DeletedBy).HasColumnName("deleted_by");
        builder.Property(x => x.DeleteReason).HasColumnName("delete_reason");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at");
        builder.Property(x => x.CreatedBy).HasColumnName("created_by");
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at");
        builder.Property(x => x.UpdatedBy).HasColumnName("updated_by");

        builder.HasIndex(x => x.Name).HasDatabaseName("idx_workspaces_name");

        // One active workspace per account-slug pair (soft-delete aware)
        builder.HasIndex(x => new { x.AccountId, x.Slug })
            .IsUnique()
            .HasFilter("deleted_at IS NULL")
            .HasDatabaseName("ux_workspaces_account_slug_active");

        // One personal workspace per account (soft-delete aware)
        builder.HasIndex(x => x.AccountId)
            .IsUnique()
            .HasFilter("is_personal = true AND deleted_at IS NULL")
            .HasDatabaseName("idx_workspaces_personal_per_account");
    }
}

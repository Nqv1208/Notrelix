using System.Text.Json;
using Notrelix.Domain.Collaboration.Preferences;
using Notrelix.Infrastructure.Data.Notifications;

namespace Notrelix.Infrastructure.Data.Configurations.Notifications;

/// <summary>
/// Maps the Collaboration notification preference matrix: one <c>notification_preference_sets</c> row per
/// person (the version; the matrix is the person's, applied in every Workspace) and the person's explicit choices in the existing
/// <c>notification_preferences</c> table. The columns of that table that the matrix does not use yet
/// (delivery mode, digest interval, quiet hours, time zone) stay as shadow properties so the table is only
/// extended, never reshaped.
/// </summary>
public sealed class NotificationPreferenceSetConfiguration : IEntityTypeConfiguration<NotificationPreferenceSet>
{
    public void Configure(EntityTypeBuilder<NotificationPreferenceSet> builder)
    {
        builder.ToTable("notification_preference_sets", DbSchemas.Notifications);

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();

        builder.Property(x => x.UserId).HasColumnName("user_id").IsRequired();
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(x => x.CreatedBy).HasColumnName("created_by");
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at");
        builder.Property(x => x.UpdatedBy).HasColumnName("updated_by");

        // Daily quiet hours, in the person's profile time zone.
        builder.OwnsOne(x => x.QuietHours, quiet =>
        {
            quiet.Property(q => q.Enabled).HasColumnName("quiet_hours_enabled").IsRequired().HasDefaultValue(false);
            quiet.Property(q => q.From).HasColumnName("quiet_hours_from").HasColumnType("time").IsRequired().HasDefaultValueSql("'21:00'");
            quiet.Property(q => q.To).HasColumnName("quiet_hours_to").HasColumnType("time").IsRequired().HasDefaultValueSql("'07:00'");
            quiet.Property(q => q.Days).HasColumnName("quiet_hours_days").IsRequired().HasMaxLength(16).HasDefaultValue(NotificationQuietHours.Weekdays);
        });
        builder.Navigation(x => x.QuietHours).IsRequired();

        // A pause: email held until this instant; null when none.
        builder.Property(x => x.PausedUntil).HasColumnName("paused_until");

        builder.HasMany(x => x.Entries)
            .WithOne()
            .HasForeignKey(x => x.SetId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(x => x.Entries).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(x => x.UserId).IsUnique().HasDatabaseName("ux_notification_preference_sets_user");
    }
}

public sealed class NotificationPreferenceEntryConfiguration : IEntityTypeConfiguration<NotificationPreferenceEntry>
{
    public void Configure(EntityTypeBuilder<NotificationPreferenceEntry> builder)
    {
        builder.ToTable("notification_preferences", DbSchemas.Notifications);

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();

        builder.Property(x => x.SetId).HasColumnName("set_id");
        builder.Property<Guid?>("WorkspaceId").HasColumnName("workspace_id"); // legacy column, always null for a set's entries
        builder.Property(x => x.UserId).HasColumnName("user_id").IsRequired();
        builder.Property(x => x.NotificationType).HasColumnName("notification_type").IsRequired().HasMaxLength(160);
        builder.Property(x => x.Channel).HasColumnName("channel").IsRequired().HasMaxLength(50);
        builder.Property(x => x.IsEnabled).HasColumnName("is_enabled").IsRequired().HasDefaultValue(true);
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at");

        // Existing columns the matrix does not use yet (quiet hours and digest delivery are later decisions).
        builder.Property<DeliveryMode>("DeliveryMode").HasColumnName("delivery_mode").HasConversion<string>().IsRequired().HasMaxLength(50).HasDefaultValue(DeliveryMode.Immediate);
        builder.Property<int?>("DigestIntervalMinutes").HasColumnName("digest_interval_minutes");
        builder.Property<JsonDocument>("QuietHoursJson").HasColumnName("quiet_hours_json").HasColumnType("jsonb").IsRequired().HasDefaultValueSql("'{}'::jsonb");
        builder.Property<string?>("Timezone").HasColumnName("timezone").HasMaxLength(80);

        builder.HasIndex(x => new { x.UserId, x.NotificationType, x.Channel }).IsUnique().HasDatabaseName("ux_notifications_preferences_global")
            .HasFilter("\"workspace_id\" IS NULL");
        builder.HasIndex("WorkspaceId", nameof(NotificationPreferenceEntry.UserId), nameof(NotificationPreferenceEntry.NotificationType), nameof(NotificationPreferenceEntry.Channel)).IsUnique().HasDatabaseName("ux_notifications_preferences_workspace")
            .HasFilter("\"workspace_id\" IS NOT NULL");
        builder.HasIndex(nameof(NotificationPreferenceEntry.UserId), "WorkspaceId").HasDatabaseName("ix_notifications_preferences_user");
    }
}

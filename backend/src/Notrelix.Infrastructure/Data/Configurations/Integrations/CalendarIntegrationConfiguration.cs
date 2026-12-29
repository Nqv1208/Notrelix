using Notrelix.Domain.Integrations.Calendar;

namespace Notrelix.Infrastructure.Data.Configurations.Integrations;

public class CalendarIntegrationConfiguration : IEntityTypeConfiguration<CalendarIntegration>
{
    public void Configure(EntityTypeBuilder<CalendarIntegration> builder)
    {
        builder.ToTable("calendar_integrations", DbSchemas.Integration);

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");

        builder.Property(x => x.AccountId).HasColumnName("account_id").IsRequired();
        builder.Property(x => x.WorkspaceId).HasColumnName("workspace_id").IsRequired();
        builder.Property(x => x.ConnectionId).HasColumnName("connection_id").IsRequired();
        builder.Property(x => x.WebhookPath).HasColumnName("webhook_path").IsRequired().HasMaxLength(64);
        builder.Property(x => x.Provider).HasColumnName("provider").HasConversion<string>().IsRequired().HasMaxLength(50);
        builder.Property(x => x.SyncDirection).HasColumnName("sync_direction").HasConversion<string>().IsRequired().HasMaxLength(20);
        builder.Property(x => x.IsActive).HasColumnName("is_active");
        builder.Property(x => x.ExternalCalendarId).HasColumnName("external_calendar_id").HasMaxLength(512);
        builder.Property(x => x.SyncStatus).HasColumnName("sync_status").HasConversion<string>().IsRequired().HasMaxLength(20).HasDefaultValue(Notrelix.Domain.Integrations.Sync.SyncStatus.Idle);
        builder.Property(x => x.SyncRunId).HasColumnName("sync_run_id");
        builder.Property(x => x.SyncStartedAt).HasColumnName("sync_started_at");
        builder.Property(x => x.LastSyncedAt).HasColumnName("last_synced_at");
        builder.Property(x => x.LastSyncEventCount).HasColumnName("last_sync_event_count").HasDefaultValue(0);
        builder.Property(x => x.LastSyncErrorCode).HasColumnName("last_sync_error_code").HasMaxLength(64);
        builder.Property(x => x.SyncRetryAfter).HasColumnName("sync_retry_after");

        builder.Ignore(x => x.IsDeleted);
        builder.Property(x => x.DeletedAt).HasColumnName("deleted_at");
        builder.Property(x => x.DeletedBy).HasColumnName("deleted_by");
        builder.Property(x => x.DeleteReason).HasColumnName("delete_reason");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at");
        builder.Property(x => x.CreatedBy).HasColumnName("created_by");
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at");
        builder.Property(x => x.UpdatedBy).HasColumnName("updated_by");

        builder.HasMany(x => x.EventLinks)
            .WithOne()
            .HasForeignKey(x => x.IntegrationId);

        builder.HasIndex(x => x.WorkspaceId).HasDatabaseName("idx_calendar_integrations_workspace_id");
        builder.HasIndex(x => x.WebhookPath).IsUnique().HasDatabaseName("ux_calendar_integrations_webhook_path");
    }
}

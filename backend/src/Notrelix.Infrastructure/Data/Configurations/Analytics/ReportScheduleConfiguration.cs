using Notrelix.Domain.Analytics.Dashboards;
using Notrelix.Domain.Analytics.Schedules;

namespace Notrelix.Infrastructure.Data.Configurations.Analytics;

public class ReportScheduleConfiguration : IEntityTypeConfiguration<ReportSchedule>
{
    public void Configure(EntityTypeBuilder<ReportSchedule> builder)
    {
        builder.ToTable("report_schedules", DbSchemas.Reporting);

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");

        builder.Property(x => x.AccountId).HasColumnName("account_id").IsRequired();
        builder.Property(x => x.WorkspaceId).HasColumnName("workspace_id").IsRequired();
        builder.Property(x => x.DashboardId).HasColumnName("dashboard_id").IsRequired();
        builder.Property(x => x.OwnerUserId).HasColumnName("owner_user_id").IsRequired();
        builder.Property(x => x.Cadence).HasColumnName("cadence").HasConversion<string>().IsRequired().HasMaxLength(20);
        builder.Property(x => x.RecipientUserIds).HasColumnName("recipient_user_ids").HasColumnType("uuid[]").IsRequired();
        builder.Property(x => x.NextRunAt).HasColumnName("next_run_at").IsRequired();
        builder.Property(x => x.LastRunAt).HasColumnName("last_run_at");

        builder.Property(x => x.CreatedAt).HasColumnName("created_at");
        builder.Property(x => x.CreatedBy).HasColumnName("created_by");
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at");
        builder.Property(x => x.UpdatedBy).HasColumnName("updated_by");

        // A deleted dashboard takes its schedules with it.
        builder.HasOne<Dashboard>().WithMany().HasForeignKey(x => x.DashboardId).OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => x.DashboardId).HasDatabaseName("idx_report_schedules_dashboard_id");
        // The worker's due-slot scan.
        builder.HasIndex(x => x.NextRunAt).HasDatabaseName("idx_report_schedules_next_run_at");
    }
}

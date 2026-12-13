using Notrelix.Domain.Analytics.Snapshots;
using Notrelix.Infrastructure.Data.Converters;

namespace Notrelix.Infrastructure.Data.Configurations.Analytics;

public class ReportingSnapshotConfiguration : IEntityTypeConfiguration<ReportingSnapshot>
{
    public void Configure(EntityTypeBuilder<ReportingSnapshot> builder)
    {
        builder.ToTable("reporting_snapshots", DbSchemas.Reporting);

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");

        builder.Property(x => x.AccountId).HasColumnName("account_id").IsRequired();
        builder.Property(x => x.WorkspaceId).HasColumnName("workspace_id").IsRequired();
        builder.Property(x => x.ReportType).HasColumnName("report_type").IsRequired().HasMaxLength(100);
        builder.Property(x => x.SchemaVersion).HasColumnName("schema_version").IsRequired().HasDefaultValue(1);
        builder.Property(x => x.Data).HasColumnName("data").HasColumnType("jsonb").HasConversion<JsonValueConverter>().IsRequired();
        builder.Property(x => x.CapturedAt).HasColumnName("captured_at").IsRequired();

        builder.Property(x => x.SubjectId).HasColumnName("subject_id");
        builder.Property(x => x.MetricId).HasColumnName("metric_id").HasMaxLength(100);
        builder.Property(x => x.MetricVersion).HasColumnName("metric_version");
        builder.Property(x => x.SourceCutoff).HasColumnName("source_cutoff");

        builder.Ignore(x => x.Payload);

        builder.HasIndex(x => x.WorkspaceId).HasDatabaseName("idx_reporting_snapshots_workspace_id");

        // The same subject, Metric version and cutoff is stored once; rows from before lineage was recorded are exempt.
        builder.HasIndex(x => new { x.WorkspaceId, x.SubjectId, x.MetricId, x.MetricVersion, x.SourceCutoff })
            .IsUnique()
            .HasFilter("metric_id IS NOT NULL")
            .HasDatabaseName("ux_reporting_snapshots_lineage");
    }
}

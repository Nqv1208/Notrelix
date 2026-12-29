using static Notrelix.Domain.Analytics.AnalyticsRuleCodes;

namespace Notrelix.Domain.Analytics.Snapshots;

public class ReportingSnapshot : Entity, IWorkspaceScoped
{
    public Guid AccountId { get; private set; }
    public Guid WorkspaceId { get; private set; }
    public string ReportType { get; private set; } = null!;
    public int SchemaVersion { get; private set; }
    public JsonValue Data { get; private set; } = null!;
    public ReportSnapshotPayload Payload => ReportSnapshotPayload.Create(ReportType, SchemaVersion, Data);
    public DateTimeOffset CapturedAt { get; private set; }

    // Lineage is null only on a row stored before it was recorded; every new capture carries it.
    public Guid? SubjectId { get; private set; }
    public string? MetricId { get; private set; }
    public int? MetricVersion { get; private set; }
    public DateTimeOffset? SourceCutoff { get; private set; }

    private ReportingSnapshot() : base() { }

    public static ReportingSnapshot Capture(Guid accountId, Guid workspaceId, ReportSnapshotPayload payload, ReportSnapshotLineage lineage, DateTimeOffset capturedAt)
    {
        Guard.NotEmpty(accountId);
        Guard.NotEmpty(workspaceId);
        Guard.NotNull(payload);
        Guard.NotNull(lineage);
        if (capturedAt == default)
            throw new BusinessRuleException(Analytics_Snapshot_CapturedAtDefault, "CapturedAt must not be the default value.");
        if (lineage.SourceCutoff > capturedAt)
            throw new BusinessRuleException(Analytics_Snapshot_LineageInvalid, "A source cannot be cut after the snapshot was captured.");

        return new ReportingSnapshot
        {
            AccountId = accountId,
            WorkspaceId = workspaceId,
            ReportType = payload.ReportType,
            SchemaVersion = payload.SchemaVersion,
            Data = payload.Data,
            CapturedAt = capturedAt,
            SubjectId = lineage.SubjectId,
            MetricId = lineage.MetricId,
            MetricVersion = lineage.MetricVersion,
            SourceCutoff = lineage.SourceCutoff
        };
    }
}

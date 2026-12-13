using static Notrelix.Domain.Analytics.AnalyticsRuleCodes;

namespace Notrelix.Domain.Analytics.Snapshots;

/// <summary>
/// Where a snapshot's figures came from: the thing counted (a dashboard widget), the Metric id and version that gave
/// the figures their meaning, and the instant the source was cut. Together they are the snapshot's identity: the same
/// subject, Metric version and cutoff is stored once.
/// </summary>
public sealed class ReportSnapshotLineage : ValueObject
{
    public Guid SubjectId { get; }
    public string MetricId { get; }
    public int MetricVersion { get; }
    public DateTimeOffset SourceCutoff { get; }

    private ReportSnapshotLineage(Guid subjectId, string metricId, int metricVersion, DateTimeOffset sourceCutoff)
    {
        SubjectId = subjectId;
        MetricId = metricId;
        MetricVersion = metricVersion;
        SourceCutoff = sourceCutoff;
    }

    public static ReportSnapshotLineage Create(Guid subjectId, string metricId, int metricVersion, DateTimeOffset sourceCutoff)
    {
        if (subjectId == Guid.Empty)
            throw new BusinessRuleException(Analytics_Snapshot_LineageInvalid, "A snapshot must name what it counted.");
        if (string.IsNullOrWhiteSpace(metricId))
            throw new BusinessRuleException(Analytics_Snapshot_LineageInvalid, "A snapshot must name its Metric.");
        if (metricVersion < 1)
            throw new BusinessRuleException(Analytics_Snapshot_LineageInvalid, "A Metric version starts at 1.");
        if (sourceCutoff == default)
            throw new BusinessRuleException(Analytics_Snapshot_LineageInvalid, "A snapshot must record the instant its source was cut.");

        return new ReportSnapshotLineage(subjectId, metricId.Trim(), metricVersion, sourceCutoff);
    }

    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return SubjectId;
        yield return MetricId;
        yield return MetricVersion;
        yield return SourceCutoff;
    }
}

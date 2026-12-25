namespace Notrelix.Infrastructure.Data.Analytics;

/// <summary>
/// The last reconcile pass of one Analytics projection over all workspaces: one row per projection, counts only, no
/// tenant column. The worker writes it; the operator reads it through <c>operators.projection_checks</c>.
/// </summary>
public sealed class ProjectionCheck
{
    public string ProjectionName { get; private set; } = null!;
    public DateTimeOffset CheckedAt { get; private set; }

    /// <summary>
    /// Every fact stored before this time is known to be in the projection, because a pass found it equal to its source
    /// or repaired it. The health read does not search older facts.
    /// </summary>
    public DateTimeOffset? VerifiedThrough { get; private set; }
    public int Workspaces { get; private set; }
    public int Drifted { get; private set; }
    public int MissingRows { get; private set; }
    public int ExtraRows { get; private set; }
    public int StaleRows { get; private set; }
    public int Failed { get; private set; }
    public int Repaired { get; private set; }

    private ProjectionCheck() { }

    public ProjectionCheck(string projectionName) => ProjectionName = projectionName;

    public void Record(ProjectionPass pass, DateTimeOffset settledBefore, DateTimeOffset checkedAt)
    {
        CheckedAt = checkedAt;
        Workspaces = pass.Workspaces;
        Drifted = pass.Drifted;
        MissingRows = pass.Missing;
        ExtraRows = pass.Extra;
        StaleRows = pass.Stale;
        Failed = pass.Failed;
        Repaired = pass.Repaired;
        if (pass.Failed == 0 && pass.Drifted == pass.Repaired)
            VerifiedThrough = settledBefore;
    }
}

/// <summary>The running totals of one reconcile pass.</summary>
public sealed record ProjectionPass(int Workspaces, int Drifted, int Missing, int Extra, int Stale, int Failed, int Repaired)
{
    public static readonly ProjectionPass Empty = new(0, 0, 0, 0, 0, 0, 0);
}

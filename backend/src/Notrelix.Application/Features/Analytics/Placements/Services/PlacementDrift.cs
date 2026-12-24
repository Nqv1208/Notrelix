namespace Notrelix.Application.Features.Analytics.Placements.Services;

/// <summary>How one projection row differs from the producer.</summary>
public enum PlacementDriftKind
{
    /// <summary>The producer has the item and the projection does not: the item is not counted.</summary>
    Missing,

    /// <summary>The projection has a row for an item the producer no longer has: a deleted item is still counted.</summary>
    Extra,

    /// <summary>Both have the item with another board, group or archive state: it is counted in the wrong place.</summary>
    Stale,
}

/// <param name="BoardId">The producer's board, or the projected one when the producer no longer has the item.</param>
public sealed record PlacementDriftRow(Guid ItemId, Guid BoardId, PlacementDriftKind Kind);

/// <summary>What a comparison of one workspace's placement projection with the producer found.</summary>
/// <param name="SourceRows">Items the producer has.</param>
/// <param name="ProjectedRows">Rows the projection has.</param>
/// <param name="Drift">Every row that differs and has had time to settle.</param>
/// <param name="Settling">Rows that differ but whose item changed so recently that the fact may still be on its way.</param>
public sealed record PlacementComparison(
    int SourceRows,
    int ProjectedRows,
    IReadOnlyList<PlacementDriftRow> Drift,
    int Settling)
{
    /// <summary>How long a changed item may differ before it counts as drift: longer than a delivery takes with its retries.</summary>
    public static readonly TimeSpan SettleTime = TimeSpan.FromMinutes(5);

    public int Count(PlacementDriftKind kind) => Drift.Count(d => d.Kind == kind);
}

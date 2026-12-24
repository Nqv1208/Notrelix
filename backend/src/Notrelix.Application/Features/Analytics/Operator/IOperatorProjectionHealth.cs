namespace Notrelix.Application.Features.Analytics.Operator;

/// <summary>Whether a projection's figures can be trusted now, worst state first.</summary>
public enum ProjectionHealthState
{
    /// <summary>A fact is dead-lettered, or one has waited longer than <see cref="ProjectionHealthPolicy.StalledAfter"/>.</summary>
    Stalled,

    /// <summary>The last reconcile found rows that differ from the source, and they were not repaired.</summary>
    Drifted,

    /// <summary>A fact has waited longer than <see cref="ProjectionHealthPolicy.LaggingAfter"/>.</summary>
    Lagging,

    /// <summary>Every fact is applied, or is younger than a delivery normally takes.</summary>
    Current,
}

/// <summary>One kind of fact a projection is fed by, counted across every workspace.</summary>
/// <param name="Waiting">Stored by the producer and not sent yet, or sent without success and still retried.</param>
/// <param name="DeadLettered">Ran out of retries; the Dead letters screen settles them.</param>
/// <param name="NotApplied">Sent, but this projection has not applied it: its consumer is behind or failed.</param>
/// <param name="Discarded">Settled by an operator without delivery, so the projection never gets it.</param>
/// <param name="OldestAt">When the oldest fact that is waiting, dead-lettered or not applied was stored.</param>
/// <param name="LastAppliedAt">When this projection last applied a fact of this kind.</param>
public sealed record ProjectionFactHealthDto(
    string MessageName,
    int Waiting,
    int DeadLettered,
    int NotApplied,
    int Discarded,
    DateTimeOffset? OldestAt,
    DateTimeOffset? LastAppliedAt);

/// <summary>What the last reconcile pass over all workspaces found. Counts only.</summary>
/// <param name="Failed">Workspaces the pass could not compare.</param>
/// <param name="Repaired">Workspaces the pass rebuilt because repair is switched on.</param>
public sealed record ProjectionCheckDto(
    DateTimeOffset CheckedAt,
    int Workspaces,
    int Drifted,
    int Missing,
    int Extra,
    int Stale,
    int Failed,
    int Repaired);

/// <param name="State">A <see cref="ProjectionHealthState"/> by name.</param>
/// <param name="LagSeconds">The age of the oldest fact that has not reached the projection; 0 when there is none.</param>
/// <param name="LastCheck">Null when the projection has no reconcile, or none has finished yet.</param>
public sealed record ProjectionHealthDto(
    string Name,
    string State,
    long LagSeconds,
    IReadOnlyList<ProjectionFactHealthDto> Facts,
    ProjectionCheckDto? LastCheck);

/// <summary>When a projection counts as behind.</summary>
public static class ProjectionHealthPolicy
{
    /// <summary>Longer than a delivery takes with all its broker retries.</summary>
    public static readonly TimeSpan LaggingAfter = TimeSpan.FromMinutes(5);

    public static readonly TimeSpan StalledAfter = TimeSpan.FromHours(1);

    /// <summary>Older facts are not searched: the operator acts on what is happening, and the search stays bounded.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromDays(7);

    public static ProjectionHealthState StateOf(TimeSpan lag, int deadLettered, ProjectionCheckDto? check) =>
        deadLettered > 0 || lag >= StalledAfter ? ProjectionHealthState.Stalled
        : check is not null && check.Drifted > check.Repaired ? ProjectionHealthState.Drifted
        : lag >= LaggingAfter ? ProjectionHealthState.Lagging
        : ProjectionHealthState.Current;
}

/// <summary>
/// The health of the Analytics projections as the platform operator reads it (UC-ANA-U01): lag, failures and the last
/// reconcile per projection. It holds projection names, fact names, counts and times, and never a workspace, a person or
/// a figure of a tenant.
/// </summary>
public interface IOperatorProjectionHealth
{
    Task<IReadOnlyList<ProjectionHealthDto>> ListAsync(CancellationToken cancellationToken);
}

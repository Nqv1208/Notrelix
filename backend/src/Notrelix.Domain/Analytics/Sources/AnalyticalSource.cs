namespace Notrelix.Domain.Analytics.Sources;

/// <summary>How a source hands its facts over: a query Analytics calls, or integration events it receives.</summary>
public enum AnalyticalSourceKind
{
    Query,
    Events
}

/// <summary>What the facts can hold, so a reader of a Metric knows what it may carry.</summary>
public enum AnalyticalSourceSecurity
{
    /// <summary>Numbers and ids only.</summary>
    Counts,

    /// <summary>Also names or titles, which may be shown only to someone who may read the resource itself.</summary>
    ResourceNames
}

/// <summary>
/// One source of facts Analytics is allowed to count, as agreed with the context that owns it. A figure is traceable to one of
/// these and nothing else (ANA-005); another context's tables are never a source.
/// </summary>
/// <param name="Id"><c>context.facts</c>, for example <c>work-management.work-report</c>.</param>
/// <param name="Owner">The context that owns the facts and restores them when they are wrong.</param>
/// <param name="Contracts">The public type names the facts arrive through: one query contract, or the integration events.</param>
/// <param name="Identity">What makes two facts the same fact.</param>
/// <param name="Scope">The tenant scope and whose resources the facts cover.</param>
/// <param name="Correction">How a changed or late fact reaches the figure.</param>
/// <param name="Deletion">What happens to the figure when the source resource is deleted or restored.</param>
public sealed record AnalyticalSource(
    string Id,
    string Owner,
    AnalyticalSourceKind Kind,
    IReadOnlyList<string> Contracts,
    string Identity,
    string Scope,
    string Correction,
    string Deletion,
    AnalyticalSourceSecurity Security);

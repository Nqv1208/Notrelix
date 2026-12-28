namespace Notrelix.Domain.Analytics.Metrics;

/// <summary>How a figure is produced: live from the source, or from a projection that can lag.</summary>
public enum MetricFreshness
{
    Live,
    Projected
}

/// <summary>
/// One released meaning of a figure: <c>id</c> + <c>version</c> name it, every other field fixes what it counts.
/// A changed meaning is a new version (a new <see cref="MetricDefinition"/>), never an edit of a released one.
/// </summary>
/// <param name="Id">Kebab-case id, for example <c>work-item-count</c>.</param>
/// <param name="Owner">The single team that owns the meaning of this id.</param>
/// <param name="Source">The id of the admitted source the figure is counted from (<see cref="Sources.AnalyticalSourceCatalog"/>).</param>
/// <param name="Unit"><c>count</c>, <c>percent</c> or <c>seconds</c>.</param>
/// <param name="Aggregation">What is computed over the source rows, for example <c>count by status category</c>.</param>
/// <param name="Filters">The filters the figure accepts.</param>
/// <param name="TimeBasis">The date a row is placed on, or <c>none</c>.</param>
/// <param name="TimeZone">The zone weeks and days are cut in.</param>
/// <param name="ZeroRule">When 0 is shown and when the figure says unavailable instead.</param>
/// <param name="AuthorizationRule">Whose resources are counted.</param>
public sealed record MetricDefinition(
    string Id,
    int Version,
    string Owner,
    string Name,
    string Meaning,
    string Unit,
    string Source,
    string Scope,
    string Aggregation,
    IReadOnlyList<string> Filters,
    string TimeBasis,
    string TimeZone,
    MetricFreshness Freshness,
    string ZeroRule,
    string AuthorizationRule)
{
    public string Key => $"{Id}:v{Version}";

    /// <summary>Equal in every field, with the filter list compared by value.</summary>
    public bool SameMeaningAs(MetricDefinition other) =>
        this with { Filters = [] } == other with { Filters = [] }
        && Filters.SequenceEqual(other.Filters);
}

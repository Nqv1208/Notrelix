using Notrelix.Domain.Analytics.Sources;
using Notrelix.Domain.Analytics.Widgets;

namespace Notrelix.Domain.Analytics.Metrics;

/// <summary>
/// The Metrics Notrelix releases, all over Work Management facts: one per dashboard widget kind, plus
/// <c>work-item-count</c>, which is read from the placement projection and has no widget kind.
/// </summary>
public static class MetricCatalog
{
    private const string Owner = "analytics";
    private const string WorkScope = "Items of the boards the viewer may read, in one workspace";
    private const string WorkZero =
        "0 is shown only when the boards are readable and hold no matching item; an unreadable or unavailable source is never 0";
    private const string WorkAuthorization = "Only boards the viewer may read are counted; others are absent, not zero";

    public const string WorkItemCountId = "work-item-count";

    public static readonly MetricRegistry Registry = Build();

    /// <summary>The Metric id a widget kind shows.</summary>
    public static string IdOf(WidgetType type) => type switch
    {
        WidgetType.ItemsByStatus => "items-by-status",
        WidgetType.CompletedVsCreated => "completed-vs-created",
        WidgetType.OpenItemsPerAssignee => "open-items-per-assignee",
        WidgetType.OverdueItems => "overdue-items",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown widget type.")
    };

    private static MetricRegistry Build()
    {
        var registry = new MetricRegistry(AnalyticalSourceCatalog.Registry);
        registry.Register(Work(
            "items-by-status", "Items by status",
            "How many live Items sit in each status category (Todo, In progress, Review, Done, none).",
            "count", "count of live Items grouped by status category", ["board", "space"], "none", MetricFreshness.Live));
        registry.Register(Work(
            "completed-vs-created", "Completed vs created",
            "Items created and Items completed in each week of the chosen period.",
            "count", "count of Items per week, by creation and by completion", ["board", "space", "weeks"], "created and completed time", MetricFreshness.Live));
        registry.Register(Work(
            "open-items-per-assignee", "Open items per person",
            "How many open Items each person holds, and how many of those are overdue.",
            "count", "count of open Items grouped by assignee", ["board", "space", "person"], "none", MetricFreshness.Live));
        registry.Register(Work(
            "overdue-items", "Overdue items",
            "Open Items past their due time, the longest overdue first.",
            "count", "count and list of open Items past the due time", ["board", "space"], "due time", MetricFreshness.Live));
        registry.Register(new MetricDefinition(
            WorkItemCountId, 1, Owner, "Work item count",
            "How many Items sit on each Board and Group, active and archived, from the placement projection.",
            "count", AnalyticalSourceCatalog.ItemPlacement, WorkScope, "count of Items grouped by Board and Group, active or archived",
            ["archive", "board", "group"], "none", "UTC", MetricFreshness.Projected,
            "0 is shown only when the projection has been built for the workspace; an unbuilt, unreadable or unavailable projection is unavailable, never 0",
            WorkAuthorization));
        return registry;
    }

    private static MetricDefinition Work(
        string id, string name, string meaning, string unit, string aggregation, string[] filters, string timeBasis, MetricFreshness freshness) =>
        new(id, 1, Owner, name, meaning, unit, AnalyticalSourceCatalog.WorkReport, WorkScope, aggregation, filters,
            timeBasis, "UTC", freshness, WorkZero, WorkAuthorization);
}

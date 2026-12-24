using System.Text.Json;
using Notrelix.Application.Features.Analytics.Dashboards.DTOs;
using Notrelix.Application.Features.Analytics.Reports;
using Notrelix.Application.Features.WorkManagement.Public.Reports;
using Notrelix.Application.Features.Workspaces.Public.SpaceSubtree;
using Notrelix.Domain.Analytics.Metrics;
using Notrelix.Domain.Analytics.Widgets;

namespace Notrelix.Application.Features.Analytics.Dashboards.Services;

/// <summary>What a widget names: the boards and spaces it covers (both empty = every board the viewer may read) and its period.</summary>
public sealed record DashboardWidgetScope(
    IReadOnlyList<Guid> BoardIds, IReadOnlyList<Guid> SpaceIds, int Weeks, int MetricVersion = WidgetConfigSchema.FirstMetricVersion)
{
    public bool IsWorkspaceWide => BoardIds.Count == 0 && SpaceIds.Count == 0;

    /// <summary>Reads a config that already passed <c>WidgetConfigValidator</c>.</summary>
    public static DashboardWidgetScope Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var scope = root.GetProperty("scope");
        return new DashboardWidgetScope(
            Ids(scope, "boardIds"), Ids(scope, "spaceIds"), root.GetProperty("weeks").GetInt32(), WidgetConfigSchema.MetricVersionOf(root));
    }

    private static IReadOnlyList<Guid> Ids(JsonElement scope, string name) =>
        scope.TryGetProperty(name, out var list)
            ? list.EnumerateArray().Select(e => Guid.Parse(e.GetString()!)).ToList()
            : [];
}

/// <summary>
/// Counts a widget's figures for one viewer. The boards a widget covers are the viewer's readable boards narrowed to the
/// widget's scope; what the viewer cannot read is left out and only flagged, so a shared dashboard never shows a count
/// the viewer could not get from the board itself.
/// </summary>
public sealed class DashboardWidgetFigures
{
    public const string Ready = "Ready";
    public const string NoReadableBoards = "NoReadableBoards";

    /// <summary>The source could not be read just now: no figure is drawn, and never a zero.</summary>
    public const string Unavailable = "Unavailable";

    private readonly IWorkReportFacts _facts;
    private readonly ISpaceSubtreeFacts _spaces;
    private readonly IActorLookupService _actors;
    private readonly ILogger<DashboardWidgetFigures> _logger;

    public DashboardWidgetFigures(
        IWorkReportFacts facts, ISpaceSubtreeFacts spaces, IActorLookupService actors, ILogger<DashboardWidgetFigures> logger)
    {
        _facts = facts;
        _spaces = spaces;
        _actors = actors;
        _logger = logger;
    }

    /// <summary>
    /// A widget's figures for the viewer. When the source cannot be read the widget answers <see cref="Unavailable"/> with no
    /// figure instead of failing the whole dashboard or showing a zero; the other widgets still draw.
    /// </summary>
    public async Task<WidgetFiguresDto> ComputeAsync(
        WidgetType type,
        DashboardWidgetScope scope,
        Guid workspaceId,
        IReadOnlyCollection<Guid> visibleBoardIds,
        IReadOnlyCollection<Guid> visibleSpaceIds,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        try
        {
            return await ComputeReadyAsync(type, scope, workspaceId, visibleBoardIds, visibleSpaceIds, now, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Widget figures of type {WidgetType} are unavailable for workspace {WorkspaceId}", type, workspaceId);
            return new WidgetFiguresDto(Unavailable, false, 0, now, null, null, null, null, null, null, null);
        }
    }

    private async Task<WidgetFiguresDto> ComputeReadyAsync(
        WidgetType type,
        DashboardWidgetScope scope,
        Guid workspaceId,
        IReadOnlyCollection<Guid> visibleBoardIds,
        IReadOnlyCollection<Guid> visibleSpaceIds,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var (boards, someHidden) = await CoveredBoardsAsync(scope, workspaceId, visibleBoardIds, visibleSpaceIds, cancellationToken);
        if (boards.Count == 0 && !scope.IsWorkspaceWide)
            return new WidgetFiguresDto(NoReadableBoards, someHidden, 0, now, null, null, null, null, null, null, null);

        var fact = await _facts.ReportAsync(workspaceId, boards, now, scope.Weeks, null, cancellationToken);
        switch (type)
        {
            case WidgetType.ItemsByStatus:
                {
                    var report = await WorkReportMapper.MapAsync(fact, _actors, cancellationToken);
                    return ReadyFigures(boards.Count, someHidden, now) with { Total = report.Total, Done = report.Done, ByStatus = report.ByStatus };
                }
            case WidgetType.CompletedVsCreated:
                {
                    var widgetFacts = await _facts.WidgetFactsAsync(workspaceId, boards, now, scope.Weeks, cancellationToken);
                    var created = widgetFacts.CreatedPerWeek.ToDictionary(w => w.WeekStart, w => w.Created);
                    var weeks = fact.CompletedPerWeek
                        .Select(w => new WidgetWeekDto(w.WeekStart, w.Completed, created.GetValueOrDefault(w.WeekStart)))
                        .ToList();
                    return ReadyFigures(boards.Count, someHidden, now) with { Weeks = weeks };
                }
            case WidgetType.OpenItemsPerAssignee:
                {
                    var report = await WorkReportMapper.MapAsync(fact, _actors, cancellationToken);
                    return ReadyFigures(boards.Count, someHidden, now) with { ByAssignee = report.ByAssignee };
                }
            case WidgetType.OverdueItems:
                {
                    var widgetFacts = await _facts.WidgetFactsAsync(workspaceId, boards, now, scope.Weeks, cancellationToken);
                    return ReadyFigures(boards.Count, someHidden, now) with
                    {
                        OverdueTotal = widgetFacts.OverdueTotal,
                        Overdue = widgetFacts.OverdueItems
                            .Select(i => new WidgetOverdueItemDto(i.ItemId, i.BoardId, i.BoardTitle, i.ItemKey, i.Name, i.DueAt))
                            .ToList(),
                    };
                }
            default:
                throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown widget type.");
        }
    }

    /// <summary>
    /// The open Items behind one workload row (a person, or the Items nobody is assigned to), over the same boards the widget
    /// counts for this viewer. An Item on a board the viewer cannot read is never listed, so the list can never show more than
    /// the figure it opens from.
    /// </summary>
    public async Task<WidgetItemsDto> ItemsOfAsync(
        DashboardWidgetScope scope,
        Guid workspaceId,
        IReadOnlyCollection<Guid> visibleBoardIds,
        IReadOnlyCollection<Guid> visibleSpaceIds,
        Guid? assigneeId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var (boards, someHidden) = await CoveredBoardsAsync(scope, workspaceId, visibleBoardIds, visibleSpaceIds, cancellationToken);
        if (boards.Count == 0 && !scope.IsWorkspaceWide)
            return new WidgetItemsDto(NoReadableBoards, someHidden, now, assigneeId, null, 0, []);

        var fact = await _facts.OpenItemsAsync(workspaceId, boards, assigneeId, cancellationToken);
        var name = assigneeId is { } id
            ? (await _actors.FindManyAsync([id], cancellationToken)).FirstOrDefault()?.Name
            : null;
        return new WidgetItemsDto(
            Ready,
            someHidden,
            now,
            assigneeId,
            name,
            fact.Total,
            fact.Items.Select(i => new WidgetItemDto(i.ItemId, i.BoardId, i.BoardTitle, i.ItemKey, i.Name, i.DueAt)).ToList());
    }

    /// <summary>The widget's config with only what the viewer may read left in its scope; the rest is never sent.</summary>
    public static JsonElement ViewerConfig(
        DashboardWidgetScope scope,
        IReadOnlyCollection<Guid> visibleBoardIds,
        IReadOnlyCollection<Guid> visibleSpaceIds)
    {
        var scopeObject = new Dictionary<string, object>();
        var boards = scope.BoardIds.Where(visibleBoardIds.Contains).ToList();
        var spaces = scope.SpaceIds.Where(visibleSpaceIds.Contains).ToList();
        if (boards.Count > 0) scopeObject["boardIds"] = boards;
        if (spaces.Count > 0) scopeObject["spaceIds"] = spaces;
        // Every stored schema is read as the current one, so a schema 1 row and a schema 2 row look alike to the client.
        return JsonSerializer.SerializeToElement(new Dictionary<string, object>
        {
            ["schemaVersion"] = WidgetConfigSchema.Current,
            ["metricVersion"] = scope.MetricVersion,
            ["scope"] = scopeObject,
            ["weeks"] = scope.Weeks
        });
    }

    /// <summary>The Metric a widget shows: its version stays what the owner chose, and the newest released one is named beside it.</summary>
    public static WidgetMetricDto MetricOf(WidgetType type, DashboardWidgetScope scope)
    {
        var id = MetricCatalog.IdOf(type);
        var latest = MetricCatalog.Registry.Latest().Single(d => d.Id == id).Version;
        return new WidgetMetricDto(id, scope.MetricVersion, latest);
    }

    private static WidgetFiguresDto ReadyFigures(int boardCount, bool someHidden, DateTimeOffset now) =>
        new(DashboardWidgetFigures.Ready, someHidden, boardCount, now, null, null, null, null, null, null, null);

    /// <summary>The boards a widget counts for the viewer, and whether its scope names one the viewer cannot read.</summary>
    public async Task<(IReadOnlyList<Guid> Boards, bool SomeHidden)> CoveredBoardsAsync(
        DashboardWidgetScope scope,
        Guid workspaceId,
        IReadOnlyCollection<Guid> visibleBoardIds,
        IReadOnlyCollection<Guid> visibleSpaceIds,
        CancellationToken cancellationToken)
    {
        if (scope.IsWorkspaceWide)
            return (visibleBoardIds.ToList(), false);

        var covered = new HashSet<Guid>();
        var someHidden = false;
        foreach (var boardId in scope.BoardIds)
        {
            if (visibleBoardIds.Contains(boardId)) covered.Add(boardId);
            else someHidden = true;
        }

        foreach (var spaceId in scope.SpaceIds)
        {
            var subtree = visibleSpaceIds.Contains(spaceId)
                ? await _spaces.GetSubtreeAsync(workspaceId, spaceId, cancellationToken)
                : null;
            if (subtree is null)
            {
                someHidden = true;
                continue;
            }

            foreach (var boardId in await _facts.BoardIdsInSpacesAsync(workspaceId, visibleBoardIds, subtree, cancellationToken))
                covered.Add(boardId);
        }

        return (covered.ToList(), someHidden);
    }
}

using System.Text.Json;
using Notrelix.Application.Features.Analytics.Dashboards.DTOs;
using Notrelix.Application.Features.Analytics.Reports;
using Notrelix.Domain.Analytics;
using Notrelix.Domain.Analytics.Dashboards;

namespace Notrelix.Application.Features.Analytics.Snapshots.Services;

/// <summary>What one snapshot holds, whichever schema it was stored with.</summary>
/// <param name="BoardIds">The boards the figures count, as far as the schema recorded them.</param>
/// <param name="BoardsRecorded">False when the schema did not record every counted board, so a later deletion cannot be seen.</param>
public sealed record DashboardWidgetSnapshotContent(
    string Title,
    string WidgetType,
    IReadOnlyCollection<Guid> BoardIds,
    bool BoardsRecorded,
    SnapshotFigures Figures);

/// <summary>
/// The numbers of a snapshot. People are ids: a name is looked up when the snapshot is read, so an old snapshot never shows the
/// name of a person who is gone. The overdue widget keeps its total and not the list of items, which is content and not a figure.
/// </summary>
public sealed record SnapshotFigures(
    int BoardCount,
    bool SomeBoardsHidden,
    int? Total,
    int? Done,
    IReadOnlyList<ReportStatusDto>? ByStatus,
    IReadOnlyList<WidgetWeekDto>? Weeks,
    IReadOnlyList<SnapshotAssignee>? ByAssignee,
    int? OverdueTotal);

public sealed record SnapshotAssignee(Guid? UserId, int Items, int Open, int Overdue);

/// <summary>
/// The stored form of a dashboard widget snapshot. Each schema version has its own reader and its own private shape, so a change
/// to a live figure never changes what an old row says; a version without a reader is refused, never guessed (ANA-016).
/// </summary>
public static class DashboardWidgetSnapshot
{
    public const string ReportType = "dashboard-widget";

    /// <summary>Schema 2 records the counted boards and keeps no person name and no item list. Schema 1 did neither.</summary>
    public const int CurrentSchema = 2;

    private static readonly JsonSerializerOptions Json = JsonSerializerOptions.Web;

    public static ReportSnapshotPayload Write(
        DashboardWidget widget, JsonElement config, IReadOnlyCollection<Guid> countedBoardIds, WidgetFiguresDto figures)
    {
        var stored = new V2(
            widget.DashboardId,
            widget.Id,
            widget.Title,
            widget.Type.ToString(),
            config,
            countedBoardIds.Order().ToList(),
            new SnapshotFigures(
                figures.BoardCount, figures.SomeBoardsHidden, figures.Total, figures.Done, figures.ByStatus, figures.Weeks,
                figures.ByAssignee?.Select(a => new SnapshotAssignee(a.UserId, a.Items, a.Open, a.Overdue)).ToList(),
                figures.OverdueTotal));
        return ReportSnapshotPayload.Create(ReportType, CurrentSchema, JsonValue.Create(JsonSerializer.Serialize(stored, Json)));
    }

    public static DashboardWidgetSnapshotContent Read(ReportSnapshotPayload payload) =>
        (payload.ReportType, payload.SchemaVersion) switch
        {
            (ReportType, 1) => ReadV1(payload.Data.Value),
            (ReportType, 2) => ReadV2(payload.Data.Value),
            _ => throw new Notrelix.Domain.Common.Exceptions.BusinessRuleException(
                AnalyticsRuleCodes.Analytics_Snapshot_UnknownSchema,
                $"This snapshot was stored as '{payload.ReportType}' schema {payload.SchemaVersion}, which this version cannot read.")
        };

    private static DashboardWidgetSnapshotContent ReadV2(string json)
    {
        var stored = Parse<V2>(json);
        return new DashboardWidgetSnapshotContent(stored.Title, stored.WidgetType, stored.BoardIds, true, stored.Figures);
    }

    private static DashboardWidgetSnapshotContent ReadV1(string json)
    {
        var stored = Parse<V1>(json);
        var f = stored.Figures;
        var named = stored.Config.Scope.BoardIds ?? [];
        var onlyNamedBoards = named.Count > 0 && stored.Config.Scope.SpaceIds is not { Count: > 0 };
        return new DashboardWidgetSnapshotContent(
            stored.Title,
            stored.WidgetType,
            named.Concat(f.Overdue?.Select(i => i.BoardId) ?? []).Distinct().ToList(),
            onlyNamedBoards,
            new SnapshotFigures(
                f.BoardCount, f.SomeBoardsHidden, f.Total, f.Done, f.ByStatus, f.Weeks,
                f.ByAssignee?.Select(a => new SnapshotAssignee(a.UserId, a.Items, a.Open, a.Overdue)).ToList(),
                f.OverdueTotal));
    }

    private static T Parse<T>(string json) =>
        JsonSerializer.Deserialize<T>(json, Json) ?? throw new JsonException("The stored snapshot is empty.");

    private sealed record V2(
        Guid DashboardId, Guid WidgetId, string Title, string WidgetType, JsonElement Config, List<Guid> BoardIds, SnapshotFigures Figures);

    private sealed record V1(string Title, string WidgetType, V1Config Config, V1Figures Figures);

    private sealed record V1Config(V1Scope Scope);

    private sealed record V1Scope(List<Guid>? BoardIds, List<Guid>? SpaceIds);

    private sealed record V1Figures(
        int BoardCount, bool SomeBoardsHidden, int? Total, int? Done, List<ReportStatusDto>? ByStatus, List<WidgetWeekDto>? Weeks,
        List<V1Assignee>? ByAssignee, int? OverdueTotal, List<V1Overdue>? Overdue);

    private sealed record V1Assignee(Guid? UserId, int Items, int Open, int Overdue);

    private sealed record V1Overdue(Guid BoardId);
}

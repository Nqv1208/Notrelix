using System.Text.Json;
using Notrelix.Application.Features.Analytics.Reports;

namespace Notrelix.Application.Features.Analytics.Dashboards.DTOs;

/// <summary>A dashboard in a list: its metadata only, never the widget configuration.</summary>
public sealed record DashboardSummaryDto(
    Guid Id,
    string Name,
    string Visibility,
    string Status,
    Guid? OwnerUserId,
    string? OwnerName,
    bool IsOwner,
    int WidgetCount,
    long Version,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt);

/// <summary>A dashboard with its widgets, as its owner or a workspace viewer opens it.</summary>
public sealed record DashboardDetailDto(
    Guid Id,
    string Name,
    string Visibility,
    string Status,
    Guid? OwnerUserId,
    string? OwnerName,
    bool IsOwner,
    long Version,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt,
    List<DashboardWidgetDto> Widgets);

/// <summary>A widget placed on a dashboard: its type, configuration as the viewer may see it, grid position and the viewer's figures.</summary>
public sealed record DashboardWidgetDto(
    Guid Id,
    string Title,
    string Type,
    JsonElement Config,
    int X,
    int Y,
    int W,
    int H,
    WidgetFiguresDto Figures,
    WidgetMetricDto Metric);

/// <summary>
/// The Metric a widget shows. A widget keeps <c>Version</c> until its owner moves it; when <c>LatestVersion</c> is higher the
/// figures are not comparable with the newer meaning, and the client says so beside the figure.
/// </summary>
public sealed record WidgetMetricDto(string Id, int Version, int LatestVersion);

public sealed record WidgetWeekDto(DateTimeOffset WeekStart, int Completed, int Created);

public sealed record WidgetOverdueItemDto(Guid ItemId, Guid BoardId, string BoardTitle, string? ItemKey, string Name, DateTimeOffset DueAt);

/// <summary>
/// One widget's figures, counted for the viewer over the boards the viewer may read. <c>State</c> is <c>Ready</c>,
/// <c>NoReadableBoards</c> (the widget names boards and the viewer may read none) or <c>Unavailable</c> (the source could not
/// be read just now); in both of the last two no figure is shown, never a zero.
/// <c>SomeBoardsHidden</c> is true when the widget names a board or space the viewer cannot read; it never carries a count
/// of what is hidden. Only the lists of the widget's kind are filled.
/// </summary>
public sealed record WidgetFiguresDto(
    string State,
    bool SomeBoardsHidden,
    int BoardCount,
    DateTimeOffset GeneratedAt,
    int? Total,
    int? Done,
    IReadOnlyList<ReportStatusDto>? ByStatus,
    IReadOnlyList<WidgetWeekDto>? Weeks,
    IReadOnlyList<ReportAssigneeDto>? ByAssignee,
    int? OverdueTotal,
    IReadOnlyList<WidgetOverdueItemDto>? Overdue);

public sealed record WidgetItemDto(Guid ItemId, Guid BoardId, string BoardTitle, string? ItemKey, string Name, DateTimeOffset? DueAt);

/// <summary>
/// The open Items behind one row of a workload widget, for the viewer: only Items on boards the viewer may read, within the
/// widget's own scope. <c>State</c> is <c>Ready</c> or <c>NoReadableBoards</c> (no list, never an empty one). <c>SomeBoardsHidden</c>
/// says the widget names boards the viewer cannot read, with no count of what is hidden. <c>Total</c> is every open Item of the
/// row; <c>Items</c> lists the first of them, earliest due first. <c>AssigneeId</c> is null for the row of unassigned Items.
/// </summary>
public sealed record WidgetItemsDto(
    string State,
    bool SomeBoardsHidden,
    DateTimeOffset GeneratedAt,
    Guid? AssigneeId,
    string? AssigneeName,
    int Total,
    IReadOnlyList<WidgetItemDto> Items);

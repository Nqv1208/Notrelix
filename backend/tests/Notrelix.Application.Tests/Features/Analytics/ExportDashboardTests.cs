using System.Text;
using Notrelix.Application.Features.Analytics.Dashboards.DTOs;
using Notrelix.Application.Features.Analytics.Dashboards.Queries.ExportDashboard;
using Notrelix.Application.Features.Analytics.Dashboards.Services;
using Notrelix.Application.Features.Analytics.Reports;
using Notrelix.Domain.Analytics.Metrics;
using Notrelix.Domain.Analytics.Widgets;
using Notrelix.Domain.Governance.Permissions;

namespace Notrelix.Application.Tests.Features.Analytics;

public class ExportDashboardTests
{
    private static readonly Guid WorkspaceId = Guid.Parse("0196a1b2-0000-7000-8000-000000000002");
    private static readonly Guid DashboardId = Guid.Parse("0196a1b2-0000-7000-8000-000000000003");
    private static readonly DateTimeOffset At = new(2026, 12, 12, 8, 30, 0, TimeSpan.Zero);

    private static DashboardDetailDto Dashboard(params DashboardWidgetDto[] widgets) =>
        new(DashboardId, "Q4", "Private", "Active", null, null, true, 1, At, null, [.. widgets]);

    private static DashboardWidgetDto Widget(string title, string type, WidgetFiguresDto figures) =>
        new(Guid.NewGuid(), title, type, default, 0, 0, 4, 3, figures, new(MetricCatalog.IdOf(Enum.Parse<WidgetType>(type)), 1, 1));

    private static WidgetFiguresDto Figures(string state = "Ready", bool hidden = false) =>
        new(state, hidden, 1, At, null, null, null, null, null, null, null);

    private static string Lines(DashboardDetailDto dashboard) =>
        Encoding.UTF8.GetString(DashboardCsv.Compose(dashboard)).TrimStart('﻿');

    [Fact]
    public void Exporting_is_the_same_read_as_opening_the_dashboard()
    {
        var query = new ExportDashboardQuery(WorkspaceId, DashboardId, "csv");

        Assert.IsAssignableFrom<IReadRequest>(query);
        Assert.Equal(PermissionAction.ViewWorkspace, ((IRequirePermission)query).Action);
    }

    [Fact]
    public void Only_csv_and_real_ids_are_accepted()
    {
        var validator = new ExportDashboardQueryValidator();

        Assert.True(validator.Validate(new ExportDashboardQuery(WorkspaceId, DashboardId, "csv")).IsValid);
        Assert.False(validator.Validate(new ExportDashboardQuery(WorkspaceId, DashboardId, "pdf")).IsValid);
        Assert.False(validator.Validate(new ExportDashboardQuery(Guid.Empty, DashboardId, "csv")).IsValid);
        Assert.False(validator.Validate(new ExportDashboardQuery(WorkspaceId, Guid.Empty, "csv")).IsValid);
    }

    [Fact]
    public void The_file_has_one_line_per_figure_the_screen_shows_with_the_metric_version()
    {
        var status = Figures() with
        {
            ByStatus = [new ReportStatusDto(null, "Doing", null, "InProgress", 5), new ReportStatusDto(null, null, null, "Done", 7)]
        };

        var lines = Lines(Dashboard(Widget("Status", "ItemsByStatus", status))).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal("widget,metric,metric_version,generated_at,dimension,label,value,detail", lines[0]);
        Assert.Equal(3, lines.Length);
        Assert.Equal("Status,items-by-status,1,2026-12-12T08:30:00Z,status,Doing,5,InProgress", lines[1]);
        Assert.Equal("Status,items-by-status,1,2026-12-12T08:30:00Z,status,Done,7,Done", lines[2]);
    }

    [Fact]
    public void A_widget_with_no_readable_board_is_unavailable_never_zero()
    {
        var csv = Lines(Dashboard(Widget("Mine", "OverdueItems", Figures("NoReadableBoards"))));

        Assert.Contains("Mine,overdue-items,1,2026-12-12T08:30:00Z,unavailable,no readable board,,", csv);
        Assert.DoesNotContain(",0,", csv);
    }

    [Fact]
    public void Hidden_boards_are_flagged_and_never_counted()
    {
        var csv = Lines(Dashboard(Widget("W", "OpenItemsPerAssignee", Figures(hidden: true) with { ByAssignee = [] })));

        Assert.Contains("note,some boards are hidden from you", csv);
    }

    [Fact]
    public void Text_a_person_typed_never_runs_in_a_spreadsheet_and_commas_are_quoted()
    {
        var figures = Figures() with
        {
            Overdue = [new WidgetOverdueItemDto(Guid.NewGuid(), Guid.NewGuid(), "=HYPERLINK(\"x\")", "K-1", "a, b", At)]
        };

        var csv = Lines(Dashboard(Widget("+SUM(A1)", "OverdueItems", figures)));

        Assert.Contains("'+SUM(A1),", csv);
        Assert.Contains("\"K-1 a, b\"", csv);
        Assert.Contains("'=HYPERLINK(\"\"x\"\")", csv);
    }

    [Fact]
    public void The_file_stops_at_the_row_cap_and_says_so()
    {
        var overdue = Enumerable.Range(0, DashboardCsv.MaxRows + 5)
            .Select(i => new WidgetOverdueItemDto(Guid.NewGuid(), Guid.NewGuid(), "B", null, $"item {i}", At))
            .ToList();

        var lines = Lines(Dashboard(Widget("W", "OverdueItems", Figures() with { Overdue = overdue })))
            .Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal(1 + DashboardCsv.MaxRows + 1, lines.Length);
        Assert.StartsWith("note,,,,truncated,", lines[^1]);
    }

    [Fact]
    public void The_file_starts_with_a_byte_order_mark_for_excel()
    {
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, DashboardCsv.Compose(Dashboard())[..3]);
    }
}

using System.Text.Json;
using Notrelix.Application.Features.Analytics.Dashboards.DTOs;
using Notrelix.Application.Features.Analytics.Reports;
using Notrelix.Application.Features.Analytics.Snapshots.Services;
using Notrelix.Domain.Analytics;
using Notrelix.Domain.Analytics.Snapshots;
using Notrelix.Domain.SharedKernel;

namespace Notrelix.Application.Tests.Features.Analytics;

public class DashboardWidgetSnapshotTests
{
    private const string Board = "0196a1b2-0000-7000-8000-00000000000a";
    private const string Hidden = "0196a1b2-0000-7000-8000-00000000000b";
    private const string Person = "0196a1b2-0000-7000-8000-00000000000c";

    /// <summary>A row exactly as schema 1 wrote it.</summary>
    private static ReportSnapshotPayload V1(string scope, string figures) => ReportSnapshotPayload.Create("dashboard-widget", 1, JsonValue.Create(
        $$$"""
        {"dashboardId":"{{{Hidden}}}","widgetId":"{{{Hidden}}}","title":"Workload","widgetType":"OpenItemsPerAssignee",
         "config":{"schemaVersion":2,"metricVersion":1,"scope":{{{scope}}},"weeks":8},
         "figures":{"state":"Ready","someBoardsHidden":true,"boardCount":1,"generatedAt":"2026-12-13T06:00:00+00:00",{{{figures}}} } }
        """));

    [Fact]
    public void A_schema_1_row_reads_its_own_figures_and_drops_the_names_it_kept()
    {
        var content = DashboardWidgetSnapshot.Read(V1(
            $$"""{"boardIds":["{{Board}}"]}""",
            $$"""
            "total":null,"done":null,"byStatus":null,"weeks":null,
            "byAssignee":[{"userId":"{{Person}}","name":"Old Name","items":5,"open":3,"overdue":1},{"userId":null,"name":null,"items":2,"open":2,"overdue":0}],
            "overdueTotal":null,"overdue":null
            """));

        Assert.Equal("Workload", content.Title);
        Assert.True(content.BoardsRecorded);
        Assert.Equal([Guid.Parse(Board)], content.BoardIds);
        Assert.Equal([new SnapshotAssignee(Guid.Parse(Person), 5, 3, 1), new SnapshotAssignee(null, 2, 2, 0)], content.Figures.ByAssignee!);
        Assert.True(content.Figures.SomeBoardsHidden);
        Assert.DoesNotContain("Old Name", JsonSerializer.Serialize(content));
    }

    [Fact]
    public void A_schema_1_row_over_the_whole_workspace_says_its_boards_were_not_recorded()
    {
        var content = DashboardWidgetSnapshot.Read(V1("{}",
            $$"""
            "overdueTotal":1,"overdue":[{"itemId":"{{Person}}","boardId":"{{Board}}","boardTitle":"Plan","itemKey":"P-1","name":"Secret item","dueAt":"2026-12-01T00:00:00+00:00"}]
            """));

        Assert.False(content.BoardsRecorded);
        Assert.Equal([Guid.Parse(Board)], content.BoardIds);
        Assert.Equal(1, content.Figures.OverdueTotal);
        Assert.DoesNotContain("Secret item", JsonSerializer.Serialize(content));
    }

    [Theory]
    [InlineData("dashboard-widget", 3)]
    [InlineData("workspace-usage", 1)]
    public void A_schema_without_a_reader_is_refused(string reportType, int version)
    {
        var payload = ReportSnapshotPayload.Create(reportType, version, JsonValue.Create("""{"title":"x","figures":{}}"""));

        var refused = Assert.Throws<Notrelix.Domain.Common.Exceptions.BusinessRuleException>(() => DashboardWidgetSnapshot.Read(payload));

        Assert.Equal(AnalyticsRuleCodes.Analytics_Snapshot_UnknownSchema, refused.RuleCode);
    }
}

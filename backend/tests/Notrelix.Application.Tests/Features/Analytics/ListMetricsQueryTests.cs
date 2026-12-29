using Notrelix.Application.Features.Analytics.Metrics.Queries.ListMetrics;
using Notrelix.Application.Features.Governance.Public.Visibility;

namespace Notrelix.Application.Tests.Features.Analytics;

public class ListMetricsQueryTests
{
    private static readonly Guid WorkspaceId = Guid.CreateVersion7();
    private static readonly Guid UserId = Guid.CreateVersion7();

    private readonly Mock<IResourceVisibility> _visibility = new();
    private readonly Mock<ICurrentRequestContext> _context = new();

    private ListMetricsQueryHandler Handler(params Guid[] visibleBoards)
    {
        _context.Setup(c => c.UserId).Returns(UserId);
        _visibility.Setup(v => v.VisibleBoardIdsAsync(WorkspaceId, UserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(visibleBoards);
        return new ListMetricsQueryHandler(_visibility.Object, _context.Object);
    }

    [Fact]
    public async Task A_member_with_a_readable_board_sees_every_released_metric_with_its_definition()
    {
        var result = await Handler(Guid.NewGuid()).Handle(new ListMetricsQuery(WorkspaceId), CancellationToken.None);

        var ids = result.Data!.Metrics.Select(m => m.Id).ToList();
        Assert.Equal(["completed-vs-created", "items-by-status", "open-items-per-assignee", "overdue-items", "work-item-count"], ids);
        var overdue = result.Data.Metrics.Single(m => m.Id == "overdue-items");
        Assert.Equal(1, overdue.Version);
        Assert.Equal("Live", overdue.Freshness);
        Assert.Equal("UTC", overdue.TimeZone);
        Assert.False(string.IsNullOrWhiteSpace(overdue.Meaning));
        Assert.False(string.IsNullOrWhiteSpace(overdue.ZeroRule));
    }

    [Fact]
    public async Task The_work_item_count_metric_is_projected_and_not_a_widget_kind()
    {
        var result = await Handler(Guid.NewGuid()).Handle(new ListMetricsQuery(WorkspaceId), CancellationToken.None);

        var count = result.Data!.Metrics.Single(m => m.Id == "work-item-count");
        Assert.Equal(1, count.Version);
        Assert.Equal("Projected", count.Freshness);
        Assert.Contains("unavailable, never 0", count.ZeroRule);
    }

    [Fact]
    public async Task A_metric_over_a_source_the_caller_cannot_read_is_absent_not_empty()
    {
        var result = await Handler().Handle(new ListMetricsQuery(WorkspaceId), CancellationToken.None);

        Assert.Empty(result.Data!.Metrics);
    }

    [Fact]
    public async Task Search_matches_the_name_and_meaning()
    {
        var result = await Handler(Guid.NewGuid()).Handle(new ListMetricsQuery(WorkspaceId, " overdue "), CancellationToken.None);

        Assert.Contains(result.Data!.Metrics, m => m.Id == "overdue-items");
        Assert.DoesNotContain(result.Data.Metrics, m => m.Id == "items-by-status");
    }
}

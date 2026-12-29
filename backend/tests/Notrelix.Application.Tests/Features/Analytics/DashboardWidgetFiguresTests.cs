using Microsoft.Extensions.Logging.Abstractions;
using Notrelix.Application.Features.Analytics.Dashboards.Services;
using Notrelix.Application.Features.WorkManagement.Public.Reports;
using Notrelix.Application.Features.Workspaces.Public.SpaceSubtree;
using Notrelix.Domain.Analytics.Widgets;

namespace Notrelix.Application.Tests.Features.Analytics;

public class DashboardWidgetFiguresTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid WorkspaceId = Guid.CreateVersion7();
    private static readonly Guid BoardA = Guid.CreateVersion7();
    private static readonly Guid BoardB = Guid.CreateVersion7();
    private static readonly Guid BoardPrivate = Guid.CreateVersion7();
    private static readonly Guid SpaceId = Guid.CreateVersion7();

    private readonly Mock<IWorkReportFacts> _facts = new();
    private readonly Mock<ISpaceSubtreeFacts> _spaces = new();
    private readonly Mock<IActorLookupService> _actors = new();

    public DashboardWidgetFiguresTests()
    {
        _actors.Setup(a => a.FindManyAsync(It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<Guid> ids, CancellationToken _) =>
                (IReadOnlyList<ActorSnapshot>)ids.Select(id => new ActorSnapshot(id, "Person", null)).ToList());
        _facts.Setup(f => f.ReportAsync(
                WorkspaceId, It.IsAny<IReadOnlyCollection<Guid>>(), Now, It.IsAny<int>(), null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new WorkReportFact(5, 3, 2, 1,
                [new WorkReportStatusFact(null, null, null, "Todo", 3)],
                [new WorkReportAssigneeFact(Guid.CreateVersion7(), 5, 3, 1)],
                [new WorkReportWeekFact(Now, 2)],
                null));
        _facts.Setup(f => f.WidgetFactsAsync(
                WorkspaceId, It.IsAny<IReadOnlyCollection<Guid>>(), Now, It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new WorkReportWidgetFact([new WorkReportCreatedWeekFact(Now, 4)], 0, []));
    }

    private DashboardWidgetFigures Service() => new(_facts.Object, _spaces.Object, _actors.Object, NullLogger<DashboardWidgetFigures>.Instance);

    private static DashboardWidgetScope Scope(Guid[]? boards = null, Guid[]? spaces = null, int weeks = 8) =>
        new(boards ?? [], spaces ?? [], weeks);

    [Fact]
    public async Task A_widget_over_a_board_the_viewer_cannot_read_counts_nothing_from_it_and_says_some_boards_are_hidden()
    {
        var figures = await Service().ComputeAsync(
            WidgetType.ItemsByStatus, Scope([BoardA, BoardPrivate]), WorkspaceId, [BoardA, BoardB], [], Now, CancellationToken.None);

        Assert.Equal(DashboardWidgetFigures.Ready, figures.State);
        Assert.True(figures.SomeBoardsHidden);
        Assert.Equal(1, figures.BoardCount);
        _facts.Verify(f => f.ReportAsync(
            WorkspaceId, It.Is<IReadOnlyCollection<Guid>>(b => b.Count == 1 && b.Single() == BoardA), Now, 8, null,
            It.IsAny<CancellationToken>()), Times.Once);
        _facts.Verify(f => f.ReportAsync(
            It.IsAny<Guid>(), It.Is<IReadOnlyCollection<Guid>>(b => b.Contains(BoardPrivate)), It.IsAny<DateTimeOffset>(),
            It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task A_widget_whose_boards_are_all_unreadable_shows_no_figure_instead_of_a_zero()
    {
        var figures = await Service().ComputeAsync(
            WidgetType.ItemsByStatus, Scope([BoardPrivate]), WorkspaceId, [BoardA], [], Now, CancellationToken.None);

        Assert.Equal(DashboardWidgetFigures.NoReadableBoards, figures.State);
        Assert.True(figures.SomeBoardsHidden);
        Assert.Null(figures.Total);
        Assert.Null(figures.ByStatus);
        _facts.Verify(f => f.ReportAsync(
            It.IsAny<Guid>(), It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<DateTimeOffset>(), It.IsAny<int>(),
            It.IsAny<Guid?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task A_workspace_wide_widget_covers_the_readable_boards_and_hides_nothing()
    {
        var figures = await Service().ComputeAsync(
            WidgetType.OpenItemsPerAssignee, Scope(), WorkspaceId, [BoardA, BoardB], [], Now, CancellationToken.None);

        Assert.False(figures.SomeBoardsHidden);
        Assert.Equal(2, figures.BoardCount);
        Assert.NotNull(figures.ByAssignee);
        _facts.Verify(f => f.ReportAsync(
            WorkspaceId, It.Is<IReadOnlyCollection<Guid>>(b => b.Count == 2 && !b.Contains(BoardPrivate)), Now, 8, null,
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task A_space_the_viewer_cannot_see_is_hidden_and_never_resolved()
    {
        var figures = await Service().ComputeAsync(
            WidgetType.ItemsByStatus, Scope(spaces: [SpaceId]), WorkspaceId, [BoardA], [], Now, CancellationToken.None);

        Assert.Equal(DashboardWidgetFigures.NoReadableBoards, figures.State);
        Assert.True(figures.SomeBoardsHidden);
        _spaces.Verify(s => s.GetSubtreeAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task A_visible_space_covers_only_its_boards_among_the_readable_ones()
    {
        _spaces.Setup(s => s.GetSubtreeAsync(WorkspaceId, SpaceId, It.IsAny<CancellationToken>())).ReturnsAsync([SpaceId]);
        _facts.Setup(f => f.BoardIdsInSpacesAsync(
                WorkspaceId, It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([BoardB]);

        var figures = await Service().ComputeAsync(
            WidgetType.ItemsByStatus, Scope(spaces: [SpaceId]), WorkspaceId, [BoardA, BoardB], [SpaceId], Now, CancellationToken.None);

        Assert.False(figures.SomeBoardsHidden);
        Assert.Equal(1, figures.BoardCount);
        _facts.Verify(f => f.ReportAsync(
            WorkspaceId, It.Is<IReadOnlyCollection<Guid>>(b => b.Single() == BoardB), Now, 8, null, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Each_kind_fills_only_its_own_figures()
    {
        var weeks = await Service().ComputeAsync(WidgetType.CompletedVsCreated, Scope(weeks: 4), WorkspaceId, [BoardA], [], Now, CancellationToken.None);
        Assert.Single(weeks.Weeks!);
        Assert.Equal(2, weeks.Weeks![0].Completed);
        Assert.Equal(4, weeks.Weeks[0].Created);
        Assert.Null(weeks.ByStatus);

        var status = await Service().ComputeAsync(WidgetType.ItemsByStatus, Scope(), WorkspaceId, [BoardA], [], Now, CancellationToken.None);
        Assert.Equal(5, status.Total);
        Assert.Null(status.Weeks);
    }

    [Fact]
    public void A_config_that_passed_validation_reads_back_into_a_scope()
    {
        var scope = DashboardWidgetScope.Parse("{\"weeks\":12,\"scope\":{\"boardIds\":[\"" + BoardA + "\"]}}");

        Assert.Equal(12, scope.Weeks);
        Assert.Equal([BoardA], scope.BoardIds);
        Assert.False(scope.IsWorkspaceWide);
        Assert.True(DashboardWidgetScope.Parse("""{"weeks":4,"scope":{}}""").IsWorkspaceWide);
    }

    [Fact]
    public async Task The_item_list_of_a_row_covers_only_the_readable_boards_and_names_the_person()
    {
        var person = Guid.CreateVersion7();
        _actors.Setup(a => a.FindManyAsync(It.Is<IReadOnlyList<Guid>>(ids => ids.Single() == person), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ActorSnapshot(person, "Ann", null)]);
        _facts.Setup(f => f.OpenItemsAsync(
                WorkspaceId, It.IsAny<IReadOnlyCollection<Guid>>(), person, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new WorkReportOpenItemsFact(
                1, [new WorkReportOpenItemFact(Guid.CreateVersion7(), BoardA, "Plan", "PLN-1", "Write", Now)]));

        var items = await Service().ItemsOfAsync(
            Scope([BoardA, BoardPrivate]), WorkspaceId, [BoardA, BoardB], [], person, Now, CancellationToken.None);

        Assert.Equal(DashboardWidgetFigures.Ready, items.State);
        Assert.True(items.SomeBoardsHidden);
        Assert.Equal("Ann", items.AssigneeName);
        Assert.Single(items.Items);
        _facts.Verify(f => f.OpenItemsAsync(
            WorkspaceId, It.Is<IReadOnlyCollection<Guid>>(b => b.Count == 1 && b.Single() == BoardA), person, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task The_item_list_of_a_widget_over_only_unreadable_boards_is_not_read_at_all()
    {
        var items = await Service().ItemsOfAsync(
            Scope([BoardPrivate]), WorkspaceId, [BoardA], [], null, Now, CancellationToken.None);

        Assert.Equal(DashboardWidgetFigures.NoReadableBoards, items.State);
        Assert.Empty(items.Items);
        _facts.Verify(f => f.OpenItemsAsync(
            It.IsAny<Guid>(), It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(WidgetType.ItemsByStatus)]
    [InlineData(WidgetType.CompletedVsCreated)]
    [InlineData(WidgetType.OpenItemsPerAssignee)]
    [InlineData(WidgetType.OverdueItems)]
    public async Task A_source_that_cannot_be_read_is_unavailable_with_no_figure_and_never_a_zero(WidgetType type)
    {
        _facts.Setup(f => f.ReportAsync(
                It.IsAny<Guid>(), It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<DateTimeOffset>(), It.IsAny<int>(),
                It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("source down"));
        _facts.Setup(f => f.WidgetFactsAsync(
                It.IsAny<Guid>(), It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<DateTimeOffset>(), It.IsAny<int>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("source down"));

        var figures = await Service().ComputeAsync(type, Scope(), WorkspaceId, [BoardA], [], Now, CancellationToken.None);

        Assert.Equal(DashboardWidgetFigures.Unavailable, figures.State);
        Assert.Equal(Now, figures.GeneratedAt);
        Assert.Null(figures.Total);
        Assert.Null(figures.ByStatus);
        Assert.Null(figures.Weeks);
        Assert.Null(figures.ByAssignee);
        Assert.Null(figures.OverdueTotal);
        Assert.Null(figures.Overdue);
    }

    [Fact]
    public async Task A_cancelled_read_is_not_turned_into_an_unavailable_figure()
    {
        _facts.Setup(f => f.ReportAsync(
                It.IsAny<Guid>(), It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<DateTimeOffset>(), It.IsAny<int>(),
                It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new OperationCanceledException());

        await Assert.ThrowsAsync<OperationCanceledException>(() => Service().ComputeAsync(
            WidgetType.ItemsByStatus, Scope(), WorkspaceId, [BoardA], [], Now, CancellationToken.None));
    }

    [Fact]
    public async Task A_healthy_source_with_nothing_on_it_is_a_ready_zero()
    {
        _facts.Setup(f => f.ReportAsync(
                WorkspaceId, It.IsAny<IReadOnlyCollection<Guid>>(), Now, It.IsAny<int>(), null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new WorkReportFact(0, 0, 0, 0, [], [], [], null));

        var figures = await Service().ComputeAsync(
            WidgetType.ItemsByStatus, Scope(), WorkspaceId, [BoardA], [], Now, CancellationToken.None);

        Assert.Equal(DashboardWidgetFigures.Ready, figures.State);
        Assert.Equal(0, figures.Total);
    }
}

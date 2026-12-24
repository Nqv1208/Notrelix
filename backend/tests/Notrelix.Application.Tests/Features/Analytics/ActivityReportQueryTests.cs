using Notrelix.Application.Features.Analytics.Reports;
using Notrelix.Application.Features.Analytics.Reports.Queries.GetCollaborationActivityReport;
using Notrelix.Application.Features.Analytics.Reports.Queries.GetDocumentsActivityReport;
using Notrelix.Application.Features.Collaboration.Public.CommentActivity;
using Notrelix.Application.Features.Documents.Public.PageActivity;
using Notrelix.Domain.Governance.Permissions;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Application.Tests.Features.Analytics;

public class ActivityReportQueryTests
{
    // 2026-12-17 is a Thursday; its Monday is 2026-12-14.
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 9, 30, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset ThisMonday = new(2026, 12, 14, 0, 0, 0, TimeSpan.Zero);
    private static readonly Guid WorkspaceId = Guid.NewGuid();
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly Guid PageId = Guid.NewGuid();
    private static readonly Guid BoardId = Guid.NewGuid();

    private readonly Mock<IPageActivityFacts> _pages = new();
    private readonly Mock<ICommentActivityFacts> _comments = new();
    private readonly FakeResourceVisibility _visibility = FakeResourceVisibility.WithBoards(BoardId);
    private readonly Mock<ICurrentRequestContext> _context = new();
    private readonly Mock<IDateTimeProvider> _clock = new();

    public ActivityReportQueryTests()
    {
        _visibility.Pages.Add(PageId);
        _context.SetupGet(c => c.UserId).Returns(UserId);
        _clock.SetupGet(c => c.UtcNow).Returns(Now);
    }

    private async Task<DocumentsActivityReportDto> DocumentsAsync(int weeks) =>
        (await new GetDocumentsActivityReportQueryHandler(_pages.Object, _visibility, _context.Object, _clock.Object)
            .Handle(new GetDocumentsActivityReportQuery(WorkspaceId, weeks), CancellationToken.None)).Data!;

    private async Task<CollaborationActivityReportDto> CollaborationAsync(int weeks) =>
        (await new GetCollaborationActivityReportQueryHandler(_comments.Object, _visibility, _context.Object, _clock.Object)
            .Handle(new GetCollaborationActivityReportQuery(WorkspaceId, weeks), CancellationToken.None)).Data!;

    [Fact]
    public async Task The_documents_report_asks_only_for_the_readable_pages_and_fills_the_quiet_weeks_with_zero()
    {
        _pages.Setup(f => f.PerWeekAsync(
                WorkspaceId, It.Is<IReadOnlyCollection<Guid>>(p => p.Single() == PageId), ThisMonday.AddDays(-14), Now, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new PageActivityWeekFact(ThisMonday, 2, 5), new PageActivityWeekFact(ThisMonday.AddDays(-14), 1, 0)]);

        var report = await DocumentsAsync(weeks: 3);

        report.GeneratedAt.Should().Be(Now);
        report.PageCount.Should().Be(1);
        report.PerWeek.Should().Equal(
            new DocumentsActivityWeekDto(ThisMonday.AddDays(-14), 1, 0),
            new DocumentsActivityWeekDto(ThisMonday.AddDays(-7), 0, 0),
            new DocumentsActivityWeekDto(ThisMonday, 2, 5));
    }

    [Fact]
    public async Task The_collaboration_report_asks_only_for_the_readable_pages_and_boards_and_fills_the_quiet_weeks_with_zero()
    {
        _comments.Setup(f => f.PerWeekAsync(
                WorkspaceId, It.Is<IReadOnlyCollection<Guid>>(p => p.Single() == PageId),
                It.Is<IReadOnlyCollection<Guid>>(b => b.Single() == BoardId), ThisMonday.AddDays(-7), Now, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new CommentActivityWeekFact(ThisMonday, 4, 3)]);

        var report = await CollaborationAsync(weeks: 2);

        (report.BoardCount, report.PageCount).Should().Be((1, 1));
        report.PerWeek.Should().Equal(
            new CollaborationActivityWeekDto(ThisMonday.AddDays(-7), 0, 0),
            new CollaborationActivityWeekDto(ThisMonday, 4, 3));
    }

    [Theory]
    [InlineData("2026-12-14T00:00:00Z", "2026-12-14T00:00:00Z")]
    [InlineData("2026-12-13T23:59:59Z", "2026-12-07T00:00:00Z")]
    [InlineData("2026-12-14T02:00:00+07:00", "2026-12-07T00:00:00Z")]
    public void A_week_starts_on_monday_midnight_utc(string now, string weekStart)
    {
        WorkReportPeriod.WeekStarts(DateTimeOffset.Parse(now), 1).Should().Equal(DateTimeOffset.Parse(weekStart));
    }

    [Fact]
    public void Both_need_only_to_view_the_workspace_and_a_period_of_one_to_twenty_six_weeks()
    {
        ((IRequirePermission)new GetDocumentsActivityReportQuery(WorkspaceId)).Action.Should().Be(PermissionAction.ViewWorkspace);
        ((IRequirePermission)new GetCollaborationActivityReportQuery(WorkspaceId)).Action.Should().Be(PermissionAction.ViewWorkspace);

        foreach (var (weeks, valid) in new[] { (1, true), (WorkReportPeriod.MaxWeeks, true), (0, false), (WorkReportPeriod.MaxWeeks + 1, false) })
        {
            new GetDocumentsActivityReportQueryValidator().Validate(new GetDocumentsActivityReportQuery(WorkspaceId, weeks)).IsValid.Should().Be(valid);
            new GetCollaborationActivityReportQueryValidator().Validate(new GetCollaborationActivityReportQuery(WorkspaceId, weeks)).IsValid.Should().Be(valid);
        }
    }
}

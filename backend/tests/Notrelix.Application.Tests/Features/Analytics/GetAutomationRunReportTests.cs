using Notrelix.Application.Features.Analytics.Reports;
using Notrelix.Application.Features.Analytics.Reports.Queries.GetAutomationRunReport;
using Notrelix.Application.Features.Automation.Public.RunOutcomes;
using Notrelix.Domain.Governance.Permissions;

namespace Notrelix.Application.Tests.Features.Analytics;

public class GetAutomationRunReportTests
{
    private static readonly Guid WorkspaceId = Guid.Parse("0196a1b2-0000-7000-8000-000000000002");
    // 2026-12-17 is a Thursday; its Monday is 2026-12-14.
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 9, 30, 0, TimeSpan.Zero);

    private static async Task<AutomationRunReportDto> RunAsync(AutomationRunOutcomeFact fact, int weeks = 8, Guid? rule = null)
    {
        var facts = new Mock<IAutomationRunFacts>();
        facts.Setup(f => f.OutcomesAsync(WorkspaceId, It.IsAny<DateTimeOffset>(), rule, It.IsAny<CancellationToken>())).ReturnsAsync(fact);
        var clock = new Mock<IDateTimeProvider>();
        clock.SetupGet(c => c.UtcNow).Returns(Now);
        var handler = new GetAutomationRunReportQueryHandler(facts.Object, clock.Object);

        return (await handler.Handle(new GetAutomationRunReportQuery(WorkspaceId, weeks, rule), CancellationToken.None)).Data!;
    }

    [Fact]
    public async Task Two_failed_and_eight_successful_runs_are_a_failure_rate_of_20_percent()
    {
        var report = await RunAsync(new AutomationRunOutcomeFact(8, 2, 0, [new("TargetGone", 1), new("Unclassified", 1)]));

        report.Runs.Should().Be(10);
        report.FailureRatePercent.Should().Be(20);
        report.FailuresByCategory.Select(c => (c.Category, c.Runs)).Should().Equal(("TargetGone", 1), ("Unclassified", 1));
    }

    [Fact]
    public async Task No_finished_run_has_no_rate_rather_than_zero_percent()
    {
        (await RunAsync(new AutomationRunOutcomeFact(0, 0, 0, []))).FailureRatePercent.Should().BeNull();
        // A cancelled run is shown but is neither a success nor a failure.
        var cancelled = await RunAsync(new AutomationRunOutcomeFact(0, 0, 3, []));
        cancelled.Runs.Should().Be(3);
        cancelled.FailureRatePercent.Should().BeNull();
    }

    [Fact]
    public async Task The_rate_is_rounded_to_a_whole_percent()
    {
        (await RunAsync(new AutomationRunOutcomeFact(2, 1, 0, []))).FailureRatePercent.Should().Be(33);
        (await RunAsync(new AutomationRunOutcomeFact(1, 2, 0, []))).FailureRatePercent.Should().Be(67);
    }

    [Fact]
    public async Task The_window_starts_on_the_monday_of_the_first_week_and_a_rule_can_narrow_it()
    {
        var rule = Guid.NewGuid();
        var report = await RunAsync(new AutomationRunOutcomeFact(1, 0, 0, []), weeks: 2, rule: rule);

        report.Since.Should().Be(new DateTimeOffset(2026, 12, 7, 0, 0, 0, TimeSpan.Zero));
        report.RuleId.Should().Be(rule);
        report.GeneratedAt.Should().Be(Now);
    }

    [Fact]
    public void It_needs_the_automation_permission_and_a_period_of_one_to_twenty_six_weeks()
    {
        ((IRequirePermission)new GetAutomationRunReportQuery(WorkspaceId)).Action.Should().Be(PermissionAction.ManageAutomation);
        var validator = new GetAutomationRunReportQueryValidator();
        validator.Validate(new GetAutomationRunReportQuery(WorkspaceId, WorkReportPeriod.MaxWeeks)).IsValid.Should().BeTrue();
        validator.Validate(new GetAutomationRunReportQuery(WorkspaceId, 0)).IsValid.Should().BeFalse();
        validator.Validate(new GetAutomationRunReportQuery(WorkspaceId, WorkReportPeriod.MaxWeeks + 1)).IsValid.Should().BeFalse();
    }
}

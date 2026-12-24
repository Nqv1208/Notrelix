using Notrelix.Application.Features.Analytics.Reports;
using Notrelix.Application.Features.Analytics.Reports.Queries.GetIntegrationSyncReport;
using Notrelix.Application.Features.Integrations.Public.SyncOutcomes;
using Notrelix.Domain.Governance.Permissions;

namespace Notrelix.Application.Tests.Features.Analytics;

public class GetIntegrationSyncReportTests
{
    private static readonly Guid WorkspaceId = Guid.NewGuid();
    // 2026-12-17 is a Thursday; its Monday is 2026-12-14.
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 9, 30, 0, TimeSpan.Zero);

    private static async Task<IntegrationSyncReportDto> RunAsync(int weeks, Guid? connection, params ConnectionSyncFact[] facts)
    {
        var source = new Mock<IConnectionSyncFacts>();
        source.Setup(f => f.ListAsync(
                WorkspaceId, new DateTimeOffset(2026, 12, 14, 0, 0, 0, TimeSpan.Zero).AddDays(-7 * (weeks - 1)), Now, connection, It.IsAny<CancellationToken>()))
            .ReturnsAsync(facts);
        var clock = new Mock<IDateTimeProvider>();
        clock.SetupGet(c => c.UtcNow).Returns(Now);
        return (await new GetIntegrationSyncReportQueryHandler(source.Object, clock.Object)
            .Handle(new GetIntegrationSyncReportQuery(WorkspaceId, weeks, connection), CancellationToken.None)).Data!;
    }

    [Fact]
    public async Task A_connection_failing_for_two_days_shows_two_days_since_its_last_success()
    {
        var id = Guid.NewGuid();
        var report = await RunAsync(2, id, new ConnectionSyncFact(id, "webhook", "failed", 9, 4, Now.AddDays(-2).AddHours(-3)));

        report.Since.Should().Be(new DateTimeOffset(2026, 12, 7, 0, 0, 0, TimeSpan.Zero));
        report.Weeks.Should().Be(2);
        report.Connections.Should().Equal(new ConnectionSyncDto(id, "webhook", "failed", 9, 4, Now.AddDays(-2).AddHours(-3), 2));
    }

    [Fact]
    public async Task A_connection_that_never_succeeded_and_one_that_keeps_no_count_stay_unknown_rather_than_zero()
    {
        var report = await RunAsync(8, null,
            new ConnectionSyncFact(Guid.NewGuid(), "webhook", "idle", 0, 0, null),
            new ConnectionSyncFact(Guid.NewGuid(), "google-calendar", "failed", null, null, Now.AddSeconds(1)));

        report.Connections[0].DaysSinceLastSuccess.Should().BeNull();
        report.Connections[1].Syncs.Should().BeNull();
        report.Connections[1].Failures.Should().BeNull();
        report.Connections[1].DaysSinceLastSuccess.Should().Be(0);
    }

    [Fact]
    public void It_needs_the_permission_that_opens_the_connections_and_a_period_of_one_to_twenty_six_weeks()
    {
        ((IRequirePermission)new GetIntegrationSyncReportQuery(WorkspaceId)).Action.Should().Be(PermissionAction.ManageIntegrations);
        var validator = new GetIntegrationSyncReportQueryValidator();
        validator.Validate(new GetIntegrationSyncReportQuery(WorkspaceId, WorkReportPeriod.MaxWeeks)).IsValid.Should().BeTrue();
        validator.Validate(new GetIntegrationSyncReportQuery(WorkspaceId, 0)).IsValid.Should().BeFalse();
        validator.Validate(new GetIntegrationSyncReportQuery(WorkspaceId, WorkReportPeriod.MaxWeeks + 1)).IsValid.Should().BeFalse();
    }
}

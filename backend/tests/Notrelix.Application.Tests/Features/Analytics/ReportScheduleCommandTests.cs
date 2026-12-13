using Notrelix.Application.Features.Analytics.Schedules.Commands.CreateReportSchedule;
using Notrelix.Application.Features.Analytics.Schedules.Commands.DeleteReportSchedule;
using Notrelix.Application.Features.Analytics.Schedules.Queries.ListReportSchedules;
using Notrelix.Domain.Analytics.Schedules;
using Notrelix.Domain.Governance.Permissions;

namespace Notrelix.Application.Tests.Features.Analytics;

public class ReportScheduleCommandTests
{
    private static readonly Guid WorkspaceId = Guid.Parse("0196a1b2-0000-7000-8000-000000000002");
    private static readonly Guid DashboardId = Guid.Parse("0196a1b2-0000-7000-8000-000000000003");

    [Fact]
    public void Scheduling_is_an_owner_write_for_a_member_with_a_verified_email_and_an_idempotency_key()
    {
        var command = new CreateReportScheduleCommand(WorkspaceId, DashboardId, "weekly", [Guid.NewGuid()]);

        ((IRequirePermission)command).Action.Should().Be(PermissionAction.ViewWorkspace);
        command.Should().BeAssignableTo<IIdempotentRequest>();
        command.Should().BeAssignableTo<IRequireVerifiedEmail>();
        new DeleteReportScheduleCommand(WorkspaceId, DashboardId, Guid.NewGuid()).Should().BeAssignableTo<IWriteRequest>();
        new ListReportSchedulesQuery(WorkspaceId, DashboardId).Should().BeAssignableTo<IReadRequest>();
    }

    [Theory]
    [InlineData("daily", 1, true)]
    [InlineData("Weekly", 3, true)]
    [InlineData("monthly", 20, true)]
    [InlineData("hourly", 1, false)]
    [InlineData("", 1, false)]
    [InlineData("weekly", 0, false)]
    [InlineData("weekly", 21, false)]
    public void The_validator_takes_a_known_cadence_and_one_to_twenty_recipients(string cadence, int recipients, bool valid)
    {
        var command = new CreateReportScheduleCommand(
            WorkspaceId, DashboardId, cadence, Enumerable.Range(0, recipients).Select(_ => Guid.NewGuid()).ToList());

        new CreateReportScheduleCommandValidator().Validate(command).IsValid.Should().Be(valid);
    }

    [Fact]
    public void The_validator_refuses_an_empty_recipient_id()
    {
        var command = new CreateReportScheduleCommand(WorkspaceId, DashboardId, "daily", [Guid.Empty]);

        new CreateReportScheduleCommandValidator().Validate(command).IsValid.Should().BeFalse();
    }

    [Fact]
    public void The_dto_names_the_cadence_in_lower_case()
    {
        var schedule = ReportSchedule.Create(Guid.NewGuid(), WorkspaceId, DashboardId, Guid.NewGuid(), ReportCadence.Monthly,
            [Guid.NewGuid()], DateTimeOffset.UtcNow);

        Notrelix.Application.Features.Analytics.Schedules.ReportScheduleDto.From(schedule).Cadence.Should().Be("monthly");
    }
}

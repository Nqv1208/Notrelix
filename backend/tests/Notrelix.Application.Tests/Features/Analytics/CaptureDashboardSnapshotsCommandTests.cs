using Notrelix.Application.Features.Analytics.Snapshots.Commands.CaptureDashboardSnapshots;
using Notrelix.Domain.Governance.Permissions;

namespace Notrelix.Application.Tests.Features.Analytics;

public class CaptureDashboardSnapshotsCommandTests
{
    private static readonly Guid WorkspaceId = Guid.Parse("0196a1b2-0000-7000-8000-000000000002");
    private static readonly Guid DashboardId = Guid.Parse("0196a1b2-0000-7000-8000-000000000003");
    private static readonly DateTimeOffset Cutoff = new(2026, 12, 13, 6, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Capturing_is_a_member_write_for_one_workspace()
    {
        var command = new CaptureDashboardSnapshotsCommand(WorkspaceId, DashboardId, Cutoff);

        Assert.IsAssignableFrom<IWriteRequest>(command);
        Assert.Equal(PermissionAction.ViewWorkspace, ((IRequirePermission)command).Action);
    }

    [Fact]
    public void Ids_are_required_and_a_named_cutoff_is_a_real_moment()
    {
        var validator = new CaptureDashboardSnapshotsCommandValidator();

        Assert.True(validator.Validate(new CaptureDashboardSnapshotsCommand(WorkspaceId, DashboardId, Cutoff)).IsValid);
        Assert.False(validator.Validate(new CaptureDashboardSnapshotsCommand(Guid.Empty, DashboardId, Cutoff)).IsValid);
        Assert.False(validator.Validate(new CaptureDashboardSnapshotsCommand(WorkspaceId, Guid.Empty, Cutoff)).IsValid);
        Assert.False(validator.Validate(new CaptureDashboardSnapshotsCommand(WorkspaceId, DashboardId, default(DateTimeOffset))).IsValid);
        Assert.True(validator.Validate(new CaptureDashboardSnapshotsCommand(WorkspaceId, DashboardId)).IsValid);
    }
}

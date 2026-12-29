using Notrelix.Application.Features.Analytics.Dashboards.Commands.CreateDashboard;
using Notrelix.Application.Features.Analytics.Dashboards.Commands.DuplicateDashboard;
using Notrelix.Domain.Governance.Permissions;

namespace Notrelix.Application.Tests.Features.Analytics;

public class DuplicateDashboardCommandTests
{
    private static readonly Guid WorkspaceId = Guid.Parse("0196a1b2-0000-7000-8000-000000000002");
    private static readonly Guid DashboardId = Guid.Parse("0196a1b2-0000-7000-8000-000000000003");

    [Theory]
    [InlineData("Copy", true)]
    [InlineData("  Copy  ", true)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    public void A_name_of_one_to_one_hundred_twenty_characters_is_required(string name, bool valid)
    {
        var result = new DuplicateDashboardCommandValidator().Validate(new DuplicateDashboardCommand(WorkspaceId, DashboardId, name));

        Assert.Equal(valid, result.IsValid);
    }

    [Fact]
    public void A_name_over_one_hundred_twenty_characters_is_refused()
    {
        var name = new string('x', CreateDashboardCommandValidator.MaxNameLength + 1);

        Assert.False(new DuplicateDashboardCommandValidator().Validate(new DuplicateDashboardCommand(WorkspaceId, DashboardId, name)).IsValid);
    }

    [Fact]
    public void Any_workspace_member_may_duplicate_and_the_duplicate_is_idempotent()
    {
        var command = new DuplicateDashboardCommand(WorkspaceId, DashboardId, "Copy");

        Assert.Equal(PermissionAction.ViewWorkspace, ((IRequirePermission)command).Action);
        Assert.IsAssignableFrom<IIdempotentRequest>(command);
    }
}

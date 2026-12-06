using Notrelix.Application.Features.Analytics.Dashboards.Commands.AddDashboardWidget;
using Notrelix.Application.Features.Analytics.Dashboards.Commands.ChangeDashboardVisibility;
using Notrelix.Domain.Analytics.Dashboards;
using Notrelix.Domain.Analytics.Widgets;
using Notrelix.Domain.Governance.Permissions;

namespace Notrelix.Application.Tests.Features.Analytics;

public class DashboardSharingCommandTests
{
    private static readonly Guid WorkspaceId = Guid.Parse("0196a1b2-0000-7000-8000-000000000002");
    private static readonly Guid DashboardId = Guid.Parse("0196a1b2-0000-7000-8000-000000000003");

    [Fact]
    public void Making_a_dashboard_visible_to_the_workspace_needs_the_manage_dashboards_action()
    {
        var command = new ChangeDashboardVisibilityCommand(WorkspaceId, DashboardId, DashboardVisibility.Workspace, 1);

        ((IRequirePermission)command).Action.Should().Be(PermissionAction.ManageDashboards);
    }

    [Fact]
    public void Making_a_dashboard_private_again_is_always_open_to_a_member_who_owns_it()
    {
        var command = new ChangeDashboardVisibilityCommand(WorkspaceId, DashboardId, DashboardVisibility.Private, 1);

        ((IRequirePermission)command).Action.Should().Be(PermissionAction.ViewWorkspace);
    }

    [Fact]
    public void The_sharing_command_is_versioned_and_needs_a_verified_email()
    {
        var command = new ChangeDashboardVisibilityCommand(WorkspaceId, DashboardId, DashboardVisibility.Workspace, 4);

        ((IExpectedVersionRequest)command).Resource.Kind.Value.Should().Be("analytics.dashboard");
        ((IExpectedVersionRequest)command).ExpectedVersion.Should().Be(4);
        command.Should().BeAssignableTo<IRequireVerifiedEmail>();
    }

    [Fact]
    public void Public_is_refused_by_the_validator()
    {
        var validator = new ChangeDashboardVisibilityCommandValidator();

        validator.Validate(new ChangeDashboardVisibilityCommand(WorkspaceId, DashboardId, DashboardVisibility.Public, 1)).IsValid.Should().BeFalse();
        validator.Validate(new ChangeDashboardVisibilityCommand(WorkspaceId, DashboardId, DashboardVisibility.Workspace, 1)).IsValid.Should().BeTrue();
        validator.Validate(new ChangeDashboardVisibilityCommand(WorkspaceId, DashboardId, DashboardVisibility.Private, 0)).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Adding_a_widget_is_an_owner_write_on_the_dashboard_version_with_an_idempotency_key()
    {
        var command = new AddDashboardWidgetCommand(WorkspaceId, DashboardId, "By status", WidgetType.ItemsByStatus, "{}", 0, 0, 4, 1, 2);

        ((IRequirePermission)command).Action.Should().Be(PermissionAction.ViewWorkspace);
        command.Should().BeAssignableTo<IIdempotentRequest>();
        ((IExpectedVersionRequest)command).ExpectedVersion.Should().Be(2);
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("  ", false)]
    [InlineData("Open items", true)]
    public void A_widget_needs_a_title(string title, bool valid)
    {
        var command = new AddDashboardWidgetCommand(WorkspaceId, DashboardId, title, WidgetType.ItemsByStatus, "{}", 0, 0, 4, 1, 1);

        new AddDashboardWidgetCommandValidator().Validate(command).IsValid.Should().Be(valid);
    }

    [Fact]
    public void A_title_over_one_hundred_and_twenty_characters_is_refused()
    {
        var command = new AddDashboardWidgetCommand(WorkspaceId, DashboardId, new string('x', 121), WidgetType.ItemsByStatus, "{}", 0, 0, 4, 1, 1);

        new AddDashboardWidgetCommandValidator().Validate(command).IsValid.Should().BeFalse();
    }
}

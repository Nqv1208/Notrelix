using Notrelix.Application.Features.Analytics.Dashboards.Queries.GetDashboardWidgetItems;
using Notrelix.Domain.Governance.Permissions;

namespace Notrelix.Application.Tests.Features.Analytics;

public class GetDashboardWidgetItemsQueryTests
{
    private static readonly Guid WorkspaceId = Guid.CreateVersion7();
    private static readonly Guid DashboardId = Guid.CreateVersion7();
    private static readonly Guid WidgetId = Guid.CreateVersion7();

    [Fact]
    public void Listing_the_items_of_a_row_is_a_workspace_read()
    {
        var query = new GetDashboardWidgetItemsQuery(WorkspaceId, DashboardId, WidgetId, null, true);

        ((IRequirePermission)query).Action.Should().Be(PermissionAction.ViewWorkspace);
        query.Should().BeAssignableTo<IReadRequest>();
    }

    [Fact]
    public void A_row_is_one_person_or_the_unassigned_items_and_never_both_or_neither()
    {
        var validator = new GetDashboardWidgetItemsQueryValidator();

        validator.Validate(new GetDashboardWidgetItemsQuery(WorkspaceId, DashboardId, WidgetId, Guid.CreateVersion7(), false)).IsValid.Should().BeTrue();
        validator.Validate(new GetDashboardWidgetItemsQuery(WorkspaceId, DashboardId, WidgetId, null, true)).IsValid.Should().BeTrue();
        validator.Validate(new GetDashboardWidgetItemsQuery(WorkspaceId, DashboardId, WidgetId, null, false)).IsValid.Should().BeFalse();
        validator.Validate(new GetDashboardWidgetItemsQuery(WorkspaceId, DashboardId, WidgetId, Guid.CreateVersion7(), true)).IsValid.Should().BeFalse();
    }
}

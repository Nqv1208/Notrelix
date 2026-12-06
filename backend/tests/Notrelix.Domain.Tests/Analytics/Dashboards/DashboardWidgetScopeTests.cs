using FluentAssertions;
using Notrelix.Domain.Analytics.Dashboards;
using Notrelix.Domain.Analytics.Widgets;

namespace Notrelix.Domain.Tests.Analytics.Dashboards;

public class DashboardWidgetScopeTests
{
    [Fact]
    public void AddWidget_ShouldSetScopeMatchingDashboard()
    {
        var accountId = Guid.NewGuid();
        var workspaceId = Guid.NewGuid();
        var dashboard = Dashboard.Create(accountId, workspaceId, "Dashboard", Guid.NewGuid(), DateTimeOffset.UtcNow);

        dashboard.AddWidget("Widget", WidgetType.ItemsByStatus, JsonValue.Create("""{"weeks":8,"scope":{}}"""), WidgetPosition.Create(0, 0, 1, 1), Guid.NewGuid(), DateTimeOffset.UtcNow);

        var widget = dashboard.Widgets.Single();
        widget.AccountId.Should().Be(accountId);
        widget.WorkspaceId.Should().Be(workspaceId);
    }

    [Fact]
    public void MultipleWidgets_ShouldAllMatchDashboardScope()
    {
        var accountId = Guid.NewGuid();
        var workspaceId = Guid.NewGuid();
        var dashboard = Dashboard.Create(accountId, workspaceId, "Dashboard", Guid.NewGuid(), DateTimeOffset.UtcNow);

        dashboard.AddWidget("A", WidgetType.ItemsByStatus, JsonValue.Create("""{"weeks":8,"scope":{}}"""), WidgetPosition.Create(0, 0, 1, 1), Guid.NewGuid(), DateTimeOffset.UtcNow);
        dashboard.AddWidget("B", WidgetType.ItemsByStatus, JsonValue.Create("""{"weeks":8,"scope":{}}"""), WidgetPosition.Create(1, 0, 1, 1), Guid.NewGuid(), DateTimeOffset.UtcNow);

        dashboard.Widgets.Should().AllSatisfy(w =>
        {
            w.AccountId.Should().Be(accountId);
            w.WorkspaceId.Should().Be(workspaceId);
        });
    }

    [Fact]
    public void AddWidget_WithUnknownWidgetType_ShouldThrow()
    {
        var dashboard = Dashboard.Create(Guid.NewGuid(), Guid.NewGuid(), "Dashboard", Guid.NewGuid(), DateTimeOffset.UtcNow);

        var act = () => dashboard.AddWidget("Bad", (WidgetType)99, JsonValue.Create("""{"weeks":8,"scope":{}}"""), WidgetPosition.Create(0, 0, 1, 1), Guid.NewGuid(), DateTimeOffset.UtcNow);

        act.Should().Throw<BusinessRuleException>()
            .WithMessage("*Unknown widget type*");
    }

    [Fact]
    public void AddWidget_WithUnknownWidgetType_ShouldNotMutateDashboard()
    {
        var dashboard = Dashboard.Create(Guid.NewGuid(), Guid.NewGuid(), "Dashboard", Guid.NewGuid(), DateTimeOffset.UtcNow);
        var versionBefore = dashboard.Version;

        var act = () => dashboard.AddWidget("Bad", (WidgetType)99, JsonValue.Create("""{"weeks":8,"scope":{}}"""), WidgetPosition.Create(0, 0, 1, 1), Guid.NewGuid(), DateTimeOffset.UtcNow);

        act.Should().Throw<BusinessRuleException>();
        dashboard.Version.Should().Be(versionBefore);
        dashboard.Widgets.Should().BeEmpty();
    }
}

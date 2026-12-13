using FluentAssertions;
using Notrelix.Domain.Analytics;
using Notrelix.Domain.Analytics.Dashboards;
using Notrelix.Domain.Analytics.Widgets;

namespace Notrelix.Domain.Tests.Analytics;

public class DashboardTests
{
    [Fact]
    public void Create_ShouldSucceed_AndRaiseEvent()
    {
        var workspaceId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var actor = Guid.NewGuid();

        var dashboard = Dashboard.Create(Guid.NewGuid(), workspaceId, "Sales Dashboard", actor, now);

        dashboard.WorkspaceId.Should().Be(workspaceId);
        dashboard.Name.Should().Be("Sales Dashboard");
        dashboard.Visibility.Should().Be(DashboardVisibility.Private);
        dashboard.Status.Should().Be(DashboardStatus.Active);
        dashboard.DomainEvents.Should().ContainSingle(e => e is DashboardCreatedDomainEvent);
    }

    [Fact]
    public void Duplicate_ShouldCopyWidgetsIntoAPrivateDashboardOwnedByTheCaller()
    {
        var now = DateTimeOffset.UtcNow;
        var owner = Guid.NewGuid();
        var caller = Guid.NewGuid();
        var source = Dashboard.Create(Guid.NewGuid(), Guid.NewGuid(), "Source", owner, now);
        source.ChangeVisibility(DashboardVisibility.Workspace, owner, now);
        var config = JsonValue.Create("{\"weeks\":8,\"scope\":{}}");
        source.AddWidget("Status", WidgetType.ItemsByStatus, config, WidgetPosition.Create(0, 0, 4, 1), owner, now);

        var copy = Dashboard.Duplicate(source, " Copy ", caller, now);

        copy.Id.Should().NotBe(source.Id);
        copy.Name.Should().Be("Copy");
        copy.OwnerUserId.Should().Be(caller);
        copy.Visibility.Should().Be(DashboardVisibility.Private);
        copy.WorkspaceId.Should().Be(source.WorkspaceId);
        var widget = copy.Widgets.Should().ContainSingle().Which;
        widget.Id.Should().NotBe(source.Widgets.Single().Id);
        widget.DashboardId.Should().Be(copy.Id);
        widget.Title.Should().Be("Status");
        widget.Config.Value.Should().Be(config.Value);
        source.Widgets.Should().ContainSingle();
        source.OwnerUserId.Should().Be(owner);
    }

    [Fact]
    public void Rename_ShouldUpdateName_AndRaiseEvent()
    {
        var now = DateTimeOffset.UtcNow;
        var actor = Guid.NewGuid();
        var dashboard = Dashboard.Create(Guid.NewGuid(), Guid.NewGuid(), "Old Name", actor, now);

        dashboard.Rename("New Name", actor, now);

        dashboard.Name.Should().Be("New Name");
        dashboard.DomainEvents.Should().Contain(e => e is DashboardRenamedDomainEvent);
    }

    [Fact]
    public void ChangeVisibility_ShouldUpdateVisibility_AndRaiseEvent()
    {
        var now = DateTimeOffset.UtcNow;
        var actor = Guid.NewGuid();
        var dashboard = Dashboard.Create(Guid.NewGuid(), Guid.NewGuid(), "Dashboard", actor, now);

        dashboard.ChangeVisibility(DashboardVisibility.Workspace, actor, now);

        dashboard.Visibility.Should().Be(DashboardVisibility.Workspace);
        dashboard.DomainEvents.Should().Contain(e => e is DashboardVisibilityChangedDomainEvent);
    }

    [Fact]
    public void ChangeVisibility_ToPublic_IsRefusedAndChangesNothing()
    {
        var now = DateTimeOffset.UtcNow;
        var actor = Guid.NewGuid();
        var dashboard = Dashboard.Create(Guid.NewGuid(), Guid.NewGuid(), "Dashboard", actor, now);

        var act = () => dashboard.ChangeVisibility(DashboardVisibility.Public, actor, now);

        act.Should().Throw<BusinessRuleException>().Which.RuleCode.Should().Be("Analytics_Dashboard_PublicVisibilityUnavailable");
        dashboard.Visibility.Should().Be(DashboardVisibility.Private);
    }

    [Fact]
    public void Create_RecordsTheCreatorAsOwner()
    {
        var actor = Guid.NewGuid();

        var dashboard = Dashboard.Create(Guid.NewGuid(), Guid.NewGuid(), "Dashboard", actor, DateTimeOffset.UtcNow);

        dashboard.OwnerUserId.Should().Be(actor);
    }

    [Fact]
    public void AddWidget_BeyondTheTwelveColumnGrid_IsRefused()
    {
        var actor = Guid.NewGuid();
        var dashboard = Dashboard.Create(Guid.NewGuid(), Guid.NewGuid(), "Dashboard", actor, DateTimeOffset.UtcNow);

        var act = () => dashboard.AddWidget("Wide", WidgetType.ItemsByStatus, JsonValue.Create("{\"weeks\":8,\"scope\":{}}"), WidgetPosition.Create(8, 0, 5, 1), actor, DateTimeOffset.UtcNow);

        act.Should().Throw<BusinessRuleException>().Which.RuleCode.Should().Be("Analytics_Widget_ExceedsGridWidth");
        dashboard.Widgets.Should().BeEmpty();
    }

    [Fact]
    public void AddWidget_WithInvalidPosition_ShouldThrowException()
    {
        var now = DateTimeOffset.UtcNow;
        var actor = Guid.NewGuid();
        var dashboard = Dashboard.Create(Guid.NewGuid(), Guid.NewGuid(), "Dashboard", actor, now);

        var act1 = () => dashboard.AddWidget("Test", WidgetType.ItemsByStatus, JsonValue.Create("{\"weeks\":8,\"scope\":{}}"), WidgetPosition.Create(-1, 0, 1, 1), actor, now);
        act1.Should().Throw<DomainException>().WithMessage("Widget coordinates (X, Y) must be non-negative.");

        var act2 = () => dashboard.AddWidget("Test", WidgetType.ItemsByStatus, JsonValue.Create("{\"weeks\":8,\"scope\":{}}"), WidgetPosition.Create(0, 0, 0, 1), actor, now);
        act2.Should().Throw<DomainException>().WithMessage("Widget dimensions (W, H) must be positive.");
    }

    [Fact]
    public void AddWidget_WithValidPosition_ShouldSucceed_AndRaiseEvent()
    {
        var now = DateTimeOffset.UtcNow;
        var actor = Guid.NewGuid();
        var dashboard = Dashboard.Create(Guid.NewGuid(), Guid.NewGuid(), "Dashboard", actor, now);
        var position = WidgetPosition.Create(0, 0, 2, 2);

        dashboard.AddWidget("Stats Widget", WidgetType.ItemsByStatus, JsonValue.Create("{\"weeks\":8,\"scope\":{}}"), position, actor, now);

        dashboard.Widgets.Should().ContainSingle();
        dashboard.Widgets.First().Title.Should().Be("Stats Widget");
        dashboard.Widgets.First().Type.Should().Be(WidgetType.ItemsByStatus);
        dashboard.Widgets.First().Position.Should().Be(position);
        dashboard.DomainEvents.Should().Contain(e => e is DashboardWidgetAddedDomainEvent);
    }

    [Fact]
    public void MoveWidget_ShouldUpdatePosition_AndRaiseEvent()
    {
        var now = DateTimeOffset.UtcNow;
        var actor = Guid.NewGuid();
        var dashboard = Dashboard.Create(Guid.NewGuid(), Guid.NewGuid(), "Dashboard", actor, now);
        var position1 = WidgetPosition.Create(0, 0, 2, 2);
        var position2 = WidgetPosition.Create(2, 2, 4, 4);

        dashboard.AddWidget("Stats Widget", WidgetType.ItemsByStatus, JsonValue.Create("{\"weeks\":8,\"scope\":{}}"), position1, actor, now);
        var widgetId = dashboard.Widgets.First().Id;

        dashboard.MoveWidget(widgetId, position2, actor, now);

        dashboard.Widgets.First().Position.Should().Be(position2);
        dashboard.DomainEvents.Should().Contain(e => e is DashboardWidgetMovedDomainEvent);
    }

    [Fact]
    public void Archive_ShouldSetStatusAndRaiseEvent()
    {
        var now = DateTimeOffset.UtcNow;
        var actor = Guid.NewGuid();
        var dashboard = Dashboard.Create(Guid.NewGuid(), Guid.NewGuid(), "Dashboard", actor, now);

        dashboard.Archive(actor, now.AddDays(1));

        dashboard.Status.Should().Be(DashboardStatus.Archived);
        dashboard.DomainEvents.Should().Contain(e => e is DashboardArchivedDomainEvent);
    }

    [Fact]
    public void RemoveWidget_ShouldRemove_AndRaiseEvent()
    {
        var now = DateTimeOffset.UtcNow;
        var actor = Guid.NewGuid();
        var dashboard = Dashboard.Create(Guid.NewGuid(), Guid.NewGuid(), "Dashboard", actor, now);
        var position = WidgetPosition.Create(0, 0, 2, 2);

        dashboard.AddWidget("Stats Widget", WidgetType.ItemsByStatus, JsonValue.Create("{\"weeks\":8,\"scope\":{}}"), position, actor, now);
        var widgetId = dashboard.Widgets.First().Id;

        dashboard.RemoveWidget(widgetId, actor, now);

        dashboard.Widgets.Should().BeEmpty();
        dashboard.DomainEvents.Should().Contain(e => e is DashboardWidgetRemovedDomainEvent);
    }

    [Fact]
    public void RemoveWidget_WithMissingWidget_ShouldThrowWidgetNotFound()
    {
        var now = DateTimeOffset.UtcNow;
        var actor = Guid.NewGuid();
        var dashboard = Dashboard.Create(Guid.NewGuid(), Guid.NewGuid(), "Dashboard", actor, now);
        var version = dashboard.Version;

        var act = () => dashboard.RemoveWidget(Guid.NewGuid(), actor, now);

        act.Should().Throw<BusinessRuleException>()
            .Where(e => e.RuleCode == AnalyticsRuleCodes.Analytics_Dashboard_WidgetNotFound);
        dashboard.Version.Should().Be(version);
        dashboard.DomainEvents.Should().NotContain(e => e is DashboardWidgetRemovedDomainEvent);
    }

    [Fact]
    public void MoveWidget_ToTheSamePosition_IsNoOp_WithoutVersionBump()
    {
        var now = DateTimeOffset.UtcNow;
        var actor = Guid.NewGuid();
        var dashboard = Dashboard.Create(Guid.NewGuid(), Guid.NewGuid(), "Dashboard", actor, now);
        var position = WidgetPosition.Create(0, 0, 2, 2);
        dashboard.AddWidget("Widget", WidgetType.ItemsByStatus, JsonValue.Create("{\"weeks\":8,\"scope\":{}}"), position, actor, now);
        var widgetId = dashboard.Widgets.First().Id;
        var version = dashboard.Version;

        dashboard.MoveWidget(widgetId, WidgetPosition.Create(0, 0, 2, 2), actor, now);

        dashboard.Version.Should().Be(version);
        dashboard.DomainEvents.OfType<DashboardWidgetMovedDomainEvent>().Should().BeEmpty();
    }

    [Theory]
    [InlineData(-1, 0, 2, 2, AnalyticsRuleCodes.Analytics_Widget_CoordinatesMustBeNonNegative)]
    [InlineData(0, -1, 2, 2, AnalyticsRuleCodes.Analytics_Widget_CoordinatesMustBeNonNegative)]
    [InlineData(0, 0, 0, 2, AnalyticsRuleCodes.Analytics_Widget_DimensionsMustBePositive)]
    [InlineData(0, 0, 2, -3, AnalyticsRuleCodes.Analytics_Widget_DimensionsMustBePositive)]
    public void MoveWidget_WithBadCoordinatesOrSize_IsRefusedAndKeepsThePosition(int x, int y, int w, int h, string ruleCode)
    {
        var now = DateTimeOffset.UtcNow;
        var actor = Guid.NewGuid();
        var dashboard = Dashboard.Create(Guid.NewGuid(), Guid.NewGuid(), "Dashboard", actor, now);
        var initial = WidgetPosition.Create(1, 1, 2, 2);
        dashboard.AddWidget("Widget", WidgetType.ItemsByStatus, JsonValue.Create("{\"weeks\":8,\"scope\":{}}"), initial, actor, now);
        var widgetId = dashboard.Widgets.First().Id;

        var act = () => dashboard.MoveWidget(widgetId, WidgetPosition.Create(x, y, w, h), actor, now);

        act.Should().Throw<BusinessRuleException>().Where(e => e.RuleCode == ruleCode);
        dashboard.Widgets.First().Position.Should().Be(initial);
    }

    [Fact]
    public void MoveWidget_WithUnknownWidget_ShouldThrowWidgetNotFound()
    {
        var now = DateTimeOffset.UtcNow;
        var actor = Guid.NewGuid();
        var dashboard = Dashboard.Create(Guid.NewGuid(), Guid.NewGuid(), "Dashboard", actor, now);

        var act = () => dashboard.MoveWidget(Guid.NewGuid(), WidgetPosition.Create(0, 0, 2, 2), actor, now);

        act.Should().Throw<BusinessRuleException>()
            .Where(e => e.RuleCode == AnalyticsRuleCodes.Analytics_Dashboard_WidgetNotFound);
    }

    [Fact]
    public void Archive_AlreadyArchived_ShouldBeNoOp()
    {
        var now = DateTimeOffset.UtcNow;
        var actor = Guid.NewGuid();
        var dashboard = Dashboard.Create(Guid.NewGuid(), Guid.NewGuid(), "Dashboard", actor, now);
        dashboard.Archive(actor, now);

        dashboard.Archive(actor, now.AddDays(1));

        dashboard.DomainEvents.OfType<DashboardCreatedDomainEvent>().Should().ContainSingle();
        dashboard.DomainEvents.OfType<DashboardArchivedDomainEvent>().Should().ContainSingle();
    }

    [Fact]
    public void AddWidget_OnArchivedDashboard_ShouldThrow()
    {
        var now = DateTimeOffset.UtcNow;
        var actor = Guid.NewGuid();
        var dashboard = Dashboard.Create(Guid.NewGuid(), Guid.NewGuid(), "Dashboard", actor, now);
        dashboard.Archive(actor, now);

        var act = () => dashboard.AddWidget("Widget", WidgetType.ItemsByStatus, JsonValue.Create("{}"), WidgetPosition.Create(0, 0, 2, 2), actor, now);

        act.Should().Throw<DomainException>().WithMessage("Archived dashboards cannot be modified.");
    }

    [Fact]
    public void RemoveWidget_OnArchivedDashboard_ShouldThrow()
    {
        var now = DateTimeOffset.UtcNow;
        var actor = Guid.NewGuid();
        var dashboard = Dashboard.Create(Guid.NewGuid(), Guid.NewGuid(), "Dashboard", actor, now);
        dashboard.Archive(actor, now);

        var act = () => dashboard.RemoveWidget(Guid.NewGuid(), actor, now);

        act.Should().Throw<DomainException>().WithMessage("Archived dashboards cannot be modified.");
    }

    [Fact]
    public void MoveWidget_OnArchivedDashboard_ShouldThrow()
    {
        var now = DateTimeOffset.UtcNow;
        var actor = Guid.NewGuid();
        var dashboard = Dashboard.Create(Guid.NewGuid(), Guid.NewGuid(), "Dashboard", actor, now);
        dashboard.Archive(actor, now);

        var act = () => dashboard.MoveWidget(Guid.NewGuid(), WidgetPosition.Create(0, 0, 2, 2), actor, now);

        act.Should().Throw<DomainException>().WithMessage("Archived dashboards cannot be modified.");
    }

    [Fact]
    public void Rename_OnArchivedDashboard_ShouldThrow()
    {
        var now = DateTimeOffset.UtcNow;
        var actor = Guid.NewGuid();
        var dashboard = Dashboard.Create(Guid.NewGuid(), Guid.NewGuid(), "Dashboard", actor, now);
        dashboard.Archive(actor, now);

        var act = () => dashboard.Rename("New Name", actor, now);

        act.Should().Throw<DomainException>().WithMessage("Archived dashboards cannot be modified.");
    }

    [Fact]
    public void ChangeVisibility_OnArchivedDashboard_ShouldThrow()
    {
        var now = DateTimeOffset.UtcNow;
        var actor = Guid.NewGuid();
        var dashboard = Dashboard.Create(Guid.NewGuid(), Guid.NewGuid(), "Dashboard", actor, now);
        dashboard.Archive(actor, now);

        var act = () => dashboard.ChangeVisibility(DashboardVisibility.Public, actor, now);

        act.Should().Throw<DomainException>().WithMessage("Archived dashboards cannot be modified.");
    }

    [Fact]
    public void AddWidget_ExceedingLimit_ShouldNotAddWidgetOrRaiseEvent()
    {
        var now = DateTimeOffset.UtcNow;
        var actor = Guid.NewGuid();
        var dashboard = Dashboard.Create(Guid.NewGuid(), Guid.NewGuid(), "Dashboard", actor, now);

        for (int i = 0; i < 50; i++)
        {
            dashboard.AddWidget($"Widget {i}", WidgetType.ItemsByStatus, JsonValue.Create("{\"weeks\":8,\"scope\":{}}"), WidgetPosition.Create(i % 10, i / 10, 2, 2), actor, now);
        }

        var act = () => dashboard.AddWidget("Overflow", WidgetType.ItemsByStatus, JsonValue.Create("{\"weeks\":8,\"scope\":{}}"), WidgetPosition.Create(0, 0, 2, 2), actor, now);
        act.Should().Throw<DomainException>();

        dashboard.Widgets.Should().HaveCount(50);
    }

    [Fact]
    public void RemoveWidget_InvalidTimestamp_ShouldNotRemoveWidget()
    {
        var now = DateTimeOffset.UtcNow;
        var actor = Guid.NewGuid();
        var dashboard = Dashboard.Create(Guid.NewGuid(), Guid.NewGuid(), "Dashboard", actor, now);
        dashboard.AddWidget("Widget", WidgetType.ItemsByStatus, JsonValue.Create("{\"weeks\":8,\"scope\":{}}"), WidgetPosition.Create(0, 0, 2, 2), actor, now);
        var widgetId = dashboard.Widgets.First().Id;

        var act = () => dashboard.RemoveWidget(widgetId, actor, default);
        act.Should().Throw<DomainException>();

        dashboard.Widgets.Should().ContainSingle();
    }

    [Fact]
    public void MoveWidget_InvalidTimestamp_ShouldNotChangePosition()
    {
        var now = DateTimeOffset.UtcNow;
        var actor = Guid.NewGuid();
        var dashboard = Dashboard.Create(Guid.NewGuid(), Guid.NewGuid(), "Dashboard", actor, now);
        var initial = WidgetPosition.Create(0, 0, 2, 2);
        dashboard.AddWidget("Widget", WidgetType.ItemsByStatus, JsonValue.Create("{\"weeks\":8,\"scope\":{}}"), initial, actor, now);
        var widgetId = dashboard.Widgets.First().Id;

        var next = WidgetPosition.Create(2, 2, 4, 4);
        var act = () => dashboard.MoveWidget(widgetId, next, actor, default);
        act.Should().Throw<DomainException>();

        dashboard.Widgets.First().Position.Should().Be(initial);
    }

    [Fact]
    public void Restore_ArchivedDashboard_BecomesActive_AndRaisesEvent()
    {
        var now = DateTimeOffset.UtcNow;
        var actor = Guid.NewGuid();
        var dashboard = Dashboard.Create(Guid.NewGuid(), Guid.NewGuid(), "Dashboard", actor, now);
        dashboard.Archive(actor, now.AddDays(1));
        var versionAfterArchive = dashboard.Version;

        dashboard.Restore(actor, now.AddDays(2));

        dashboard.Status.Should().Be(DashboardStatus.Active);
        dashboard.Version.Should().Be(versionAfterArchive + 1);
        dashboard.DomainEvents.OfType<DashboardRestoredDomainEvent>().Should().ContainSingle();
    }

    [Fact]
    public void Restore_ActiveDashboard_IsNoOp()
    {
        var now = DateTimeOffset.UtcNow;
        var actor = Guid.NewGuid();
        var dashboard = Dashboard.Create(Guid.NewGuid(), Guid.NewGuid(), "Dashboard", actor, now);
        var version = dashboard.Version;

        dashboard.Restore(actor, now.AddDays(1));

        dashboard.Status.Should().Be(DashboardStatus.Active);
        dashboard.Version.Should().Be(version);
        dashboard.DomainEvents.Should().NotContain(e => e is DashboardRestoredDomainEvent);
    }

    [Fact]
    public void Restore_WithEmptyActor_ShouldThrow()
    {
        var now = DateTimeOffset.UtcNow;
        var actor = Guid.NewGuid();
        var dashboard = Dashboard.Create(Guid.NewGuid(), Guid.NewGuid(), "Dashboard", actor, now);
        dashboard.Archive(actor, now.AddDays(1));

        var act = () => dashboard.Restore(Guid.Empty, now.AddDays(2));

        act.Should().Throw<DomainException>();
        dashboard.Status.Should().Be(DashboardStatus.Archived);
    }

    [Fact]
    public void Rename_ToTheSameName_IsNoOp_WithoutVersionBumpOrEvent()
    {
        var now = DateTimeOffset.UtcNow;
        var actor = Guid.NewGuid();
        var dashboard = Dashboard.Create(Guid.NewGuid(), Guid.NewGuid(), "Weekly", actor, now);
        var version = dashboard.Version;

        dashboard.Rename("  Weekly  ", actor, now.AddDays(1));

        dashboard.Version.Should().Be(version);
        dashboard.DomainEvents.Should().NotContain(e => e is DashboardRenamedDomainEvent);
    }
}

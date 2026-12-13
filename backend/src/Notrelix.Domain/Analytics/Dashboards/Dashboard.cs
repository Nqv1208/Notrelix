using Notrelix.Domain.Analytics.Dashboards.Events;
using Notrelix.Domain.Analytics.Rules;
using Notrelix.Domain.Analytics.Widgets;
using static Notrelix.Domain.Analytics.AnalyticsRuleCodes;

namespace Notrelix.Domain.Analytics.Dashboards;

public class Dashboard : AggregateRoot, IWorkspaceScoped
{
    public Guid AccountId { get; private set; }
    public Guid WorkspaceId { get; private set; }
    public string Name { get; private set; } = null!;
    /// <summary>The member who owns the dashboard; only the owner changes it. Null for a dashboard made before ownership was recorded (its creator owns it).</summary>
    public Guid? OwnerUserId { get; private set; }
    public DashboardVisibility Visibility { get; private set; }
    public DashboardStatus Status { get; private set; }

    private readonly List<DashboardWidget> _widgets = new();
    public IReadOnlyCollection<DashboardWidget> Widgets => _widgets.AsReadOnly();

    private const int MaxWidgets = 50;

    private Dashboard() : base() { }

    public static Dashboard Create(Guid accountId, Guid workspaceId, string name, Guid createdBy, DateTimeOffset createdAt)
    {
        Guard.NotEmpty(workspaceId);
        Guard.NotNullOrWhiteSpace(name);
        Guard.NotEmpty(accountId);

        var dashboard = new Dashboard
        {
            AccountId = accountId,
            WorkspaceId = workspaceId,
            Name = name.Trim(),
            OwnerUserId = createdBy,
            Visibility = DashboardVisibility.Private,
            Status = DashboardStatus.Active
        };

        dashboard.SetAuditOnCreate(createdBy, createdAt);
        dashboard.RaiseDomainEvent(new DashboardCreatedDomainEvent(accountId, workspaceId, dashboard.Id, createdBy, createdAt));
        return dashboard;
    }

    /// <summary>
    /// A private copy of <paramref name="source"/>'s configuration (title and every widget with its config and position)
    /// owned by <paramref name="createdBy"/>. No figure, snapshot or sharing state is copied.
    /// </summary>
    public static Dashboard Duplicate(Dashboard source, string name, Guid createdBy, DateTimeOffset createdAt)
    {
        var copy = Create(source.AccountId, source.WorkspaceId, name, createdBy, createdAt);
        foreach (var w in source.Widgets)
            copy._widgets.Add(DashboardWidget.Create(copy.AccountId, copy.WorkspaceId, copy.Id, w.Title, w.Type, JsonValue.Create(w.Config.Value),
                WidgetPosition.Create(w.Position.X, w.Position.Y, w.Position.W, w.Position.H)));  // fresh value objects: an owned instance is never shared between rows
        return copy;
    }

    public void Rename(string name, Guid updatedBy, DateTimeOffset updatedAt)
    {
        EnsureActive();
        Guard.NotEmpty(updatedBy);
        Guard.NotNullOrWhiteSpace(name);

        var normalizedName = name.Trim();
        if (Name == normalizedName) return;

        var pending = PrepareAuditUpdate(updatedBy, updatedAt);
        Name = normalizedName;
        ApplyAuditUpdate(pending);
        IncrementVersion();
        RaiseDomainEvent(new DashboardRenamedDomainEvent(AccountId, WorkspaceId, Id, Name, updatedBy, updatedAt));
    }

    public void ChangeVisibility(DashboardVisibility visibility, Guid updatedBy, DateTimeOffset updatedAt)
    {
        EnsureActive();
        Guard.NotEmpty(updatedBy);
        if (visibility == DashboardVisibility.Public)
            throw new BusinessRuleException(Analytics_Dashboard_PublicVisibilityUnavailable, "A dashboard cannot be made public.");
        if (Visibility == visibility) return;

        var pending = PrepareAuditUpdate(updatedBy, updatedAt);
        Visibility = visibility;
        ApplyAuditUpdate(pending);
        IncrementVersion();
        RaiseDomainEvent(new DashboardVisibilityChangedDomainEvent(AccountId, WorkspaceId, Id, Visibility, updatedBy, updatedAt));
    }

    public DashboardWidget AddWidget(string title, WidgetType type, JsonValue config, WidgetPosition position, Guid updatedBy, DateTimeOffset updatedAt)
    {
        EnsureActive();
        Guard.NotEmpty(updatedBy);
        Guard.NotNullOrWhiteSpace(title);
        WidgetRules.ValidatePosition(position);

        if (_widgets.Count >= MaxWidgets)
            throw new BusinessRuleException(Analytics_Dashboard_WidgetLimitExceeded, $"Cannot add more than {MaxWidgets} widgets to a dashboard.");

        var widget = DashboardWidget.Create(AccountId, WorkspaceId, Id, title, type, config, position);
        var pending = PrepareAuditUpdate(updatedBy, updatedAt);
        _widgets.Add(widget);
        ApplyAuditUpdate(pending);
        IncrementVersion();
        RaiseDomainEvent(new DashboardWidgetAddedDomainEvent(AccountId, WorkspaceId, Id, widget.Id, updatedBy, updatedAt));
        return widget;
    }

    public void RemoveWidget(Guid widgetId, Guid updatedBy, DateTimeOffset updatedAt)
    {
        EnsureActive();
        Guard.NotEmpty(updatedBy);
        var widget = _widgets.FirstOrDefault(w => w.Id == widgetId);
        if (widget is null)
        {
            throw new BusinessRuleException(Analytics_Dashboard_WidgetNotFound, $"Widget '{widgetId}' not found on this dashboard.");
        }

        var pending = PrepareAuditUpdate(updatedBy, updatedAt);
        _widgets.Remove(widget);
        ApplyAuditUpdate(pending);
        IncrementVersion();
        RaiseDomainEvent(new DashboardWidgetRemovedDomainEvent(AccountId, WorkspaceId, Id, widgetId, updatedBy, updatedAt));
    }

    public void MoveWidget(Guid widgetId, WidgetPosition newPosition, Guid updatedBy, DateTimeOffset updatedAt)
    {
        EnsureActive();
        Guard.NotEmpty(updatedBy);
        WidgetRules.ValidatePosition(newPosition);

        var widget = _widgets.FirstOrDefault(w => w.Id == widgetId);
        if (widget is null)
        {
            throw new BusinessRuleException(Analytics_Dashboard_WidgetNotFound, $"Widget '{widgetId}' not found on this dashboard.");
        }

        if (widget.Position == newPosition) return;

        var pending = PrepareAuditUpdate(updatedBy, updatedAt);
        widget.UpdatePosition(newPosition);
        ApplyAuditUpdate(pending);
        IncrementVersion();
        RaiseDomainEvent(new DashboardWidgetMovedDomainEvent(AccountId, WorkspaceId, Id, widgetId, newPosition, updatedBy, updatedAt));
    }

    public void Archive(Guid archivedBy, DateTimeOffset archivedAt)
    {
        if (Status == DashboardStatus.Archived) return;

        var pending = PrepareAuditUpdate(archivedBy, archivedAt);
        Status = DashboardStatus.Archived;
        ApplyAuditUpdate(pending);
        IncrementVersion();
        RaiseDomainEvent(new DashboardArchivedDomainEvent(AccountId, WorkspaceId, Id, archivedBy, archivedAt));
    }

    /// <summary>
    /// Returns an archived dashboard to Active. The product text names no restore window, so any archived dashboard
    /// may be restored (Owner question in the analytics use-case doc). Restoring an active dashboard is a no-op.
    /// </summary>
    public void Restore(Guid restoredBy, DateTimeOffset restoredAt)
    {
        if (Status == DashboardStatus.Active) return;
        Guard.NotEmpty(restoredBy);

        var pending = PrepareAuditUpdate(restoredBy, restoredAt);
        Status = DashboardStatus.Active;
        ApplyAuditUpdate(pending);
        IncrementVersion();
        RaiseDomainEvent(new DashboardRestoredDomainEvent(AccountId, WorkspaceId, Id, restoredBy, restoredAt));
    }

    private void EnsureActive()
    {
        if (Status != DashboardStatus.Active)
        {
            throw new BusinessRuleException(
                Analytics_Dashboard_ArchivedReadOnly,
                "Archived dashboards cannot be modified.");
        }
    }
}

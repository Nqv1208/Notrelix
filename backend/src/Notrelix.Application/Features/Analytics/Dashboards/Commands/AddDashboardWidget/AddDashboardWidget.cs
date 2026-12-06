using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Analytics.Abstractions;
using Notrelix.Application.Features.Analytics.Dashboards.Services;
using Notrelix.Application.Features.Governance.Public.Visibility;
using Notrelix.Domain.Analytics.Widgets;

namespace Notrelix.Application.Features.Analytics.Dashboards.Commands.AddDashboardWidget;

/// <summary>
/// Adds one widget to a dashboard the caller owns. The config is the one contract of every kind
/// (<c>{ scope: { boardIds?, spaceIds? }, weeks: 4|8|12|26 }</c>); an unknown key or value is refused with
/// <c>Analytics_Dashboard_InvalidWidgetConfig</c>. Every board and space the config names must be readable by the owner
/// (an unreadable one is answered like a made-up id), so a widget never binds to a source its owner cannot see. A retry
/// under the same Idempotency-Key returns the widget the first attempt added.
/// </summary>
[IdempotencyOperation("analytics.dashboard.add-widget.v1")]
public record AddDashboardWidgetCommand(
    Guid WorkspaceId, Guid DashboardId, string Title, WidgetType Type, string Config, int X, int Y, int W, int H, long ExpectedVersion)
    : ICommand<Result<Guid>>, IWriteRequest, IAuthenticatedRequest, IWorkspaceRequest, IRequirePermission, IRequireVerifiedEmail, IIdempotentRequest, IExpectedVersionRequest
{
    public PermissionAction Action => PermissionAction.ViewWorkspace;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId, WorkspaceId);
    ResourceRef IExpectedVersionRequest.Resource => ResourceRef.Create(ResourceKind.Create("analytics.dashboard"), DashboardId, WorkspaceId);
}

public class AddDashboardWidgetCommandHandler : IRequestHandler<AddDashboardWidgetCommand, Result<Guid>>
{
    private readonly IReportingDbContext _context;
    private readonly ICurrentRequestContext _requestContext;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly IResourceVisibility _visibility;

    public AddDashboardWidgetCommandHandler(
        IReportingDbContext context,
        ICurrentRequestContext requestContext,
        IDateTimeProvider dateTimeProvider,
        IResourceVisibility visibility)
    {
        _context = context;
        _requestContext = requestContext;
        _dateTimeProvider = dateTimeProvider;
        _visibility = visibility;
    }

    public async Task<Result<Guid>> Handle(AddDashboardWidgetCommand request, CancellationToken cancellationToken)
    {
        var userId = _requestContext.UserId;
        var dashboard = await DashboardOwnership.OwnedBy(_context, request.WorkspaceId, userId)
            .Include(d => d.Widgets)
            .FirstOrDefaultAsync(d => d.Id == request.DashboardId, cancellationToken)
            ?? throw DashboardOwnership.NotFound(request.DashboardId);

        // The aggregate validates the config contract (Analytics_Dashboard_InvalidWidgetConfig) before anything is read from it.
        var widget = dashboard.AddWidget(
            request.Title.Trim(),
            request.Type,
            JsonValue.Create(request.Config),
            WidgetPosition.Create(request.X, request.Y, request.W, request.H),
            userId,
            _dateTimeProvider.UtcNow);

        // A widget only binds to sources its owner can read; nothing is saved when one is not.
        var scope = DashboardWidgetScope.Parse(request.Config);
        if (scope.BoardIds.Count > 0)
        {
            var boards = await _visibility.VisibleBoardIdsAsync(request.WorkspaceId, userId, cancellationToken);
            var unreadable = scope.BoardIds.FirstOrDefault(id => !boards.Contains(id));
            if (unreadable != Guid.Empty) throw new NotFoundException("Board", unreadable);
        }

        if (scope.SpaceIds.Count > 0)
        {
            var spaces = await _visibility.VisibleSpaceIdsAsync(request.WorkspaceId, userId, cancellationToken);
            var unreadable = scope.SpaceIds.FirstOrDefault(id => !spaces.Contains(id));
            if (unreadable != Guid.Empty) throw new NotFoundException("Space", unreadable);
        }

        _context.DashboardWidgets.Add(widget);
        return Result<Guid>.Success(widget.Id);
    }
}

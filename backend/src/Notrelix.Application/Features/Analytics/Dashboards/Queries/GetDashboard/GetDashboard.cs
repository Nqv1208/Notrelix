using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Analytics.Abstractions;
using Notrelix.Application.Features.Analytics.Dashboards.DTOs;
using Notrelix.Application.Features.Analytics.Dashboards.Services;
using Notrelix.Application.Features.Governance.Public.Visibility;

namespace Notrelix.Application.Features.Analytics.Dashboards.Queries.GetDashboard;

/// <summary>
/// Opens one dashboard with its widgets and the figures of each, counted for the viewer. The owner may open any of their
/// dashboards; another member may open one the owner made Workspace-visible (and Active). Anyone else, and a dashboard
/// that does not exist, gets the same NotFound. Each widget covers only the boards the viewer may read; what is left out is
/// flagged on the widget and never counted.
/// </summary>
public sealed record GetDashboardQuery(Guid WorkspaceId, Guid DashboardId)
    : IQuery<Result<DashboardDetailDto>>, IReadRequest, IWorkspaceRequest, IAuthenticatedRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ViewWorkspace;
    public ResourceRef? Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId, WorkspaceId);
}

public sealed class GetDashboardQueryHandler : IRequestHandler<GetDashboardQuery, Result<DashboardDetailDto>>
{
    private readonly IReportingDbContext _context;
    private readonly ICurrentRequestContext _requestContext;
    private readonly IResourceVisibility _visibility;
    private readonly DashboardWidgetFigures _figures;
    private readonly IActorLookupService _actors;
    private readonly IDateTimeProvider _clock;

    public GetDashboardQueryHandler(
        IReportingDbContext context,
        ICurrentRequestContext requestContext,
        IResourceVisibility visibility,
        DashboardWidgetFigures figures,
        IActorLookupService actors,
        IDateTimeProvider clock)
    {
        _context = context;
        _requestContext = requestContext;
        _visibility = visibility;
        _figures = figures;
        _actors = actors;
        _clock = clock;
    }

    public async Task<Result<DashboardDetailDto>> Handle(GetDashboardQuery request, CancellationToken cancellationToken)
    {
        var userId = _requestContext.UserId;
        var dashboard = await DashboardOwnership.OpenableBy(_context, request.WorkspaceId, userId)
            .AsNoTracking()
            .Include(d => d.Widgets)
            .FirstOrDefaultAsync(d => d.Id == request.DashboardId, cancellationToken)
            ?? throw DashboardOwnership.NotFound(request.DashboardId);

        IReadOnlyList<Guid> boards = [];
        IReadOnlyList<Guid> spaces = [];
        if (dashboard.Widgets.Count > 0)
        {
            boards = await _visibility.VisibleBoardIdsAsync(request.WorkspaceId, userId, cancellationToken);
            spaces = await _visibility.VisibleSpaceIdsAsync(request.WorkspaceId, userId, cancellationToken);
        }

        var now = _clock.UtcNow;
        var widgets = new List<DashboardWidgetDto>();
        foreach (var w in dashboard.Widgets.OrderBy(w => w.Position.Y).ThenBy(w => w.Position.X))
        {
            var scope = DashboardWidgetScope.Parse(w.Config.Value);
            var figures = await _figures.ComputeAsync(w.Type, scope, request.WorkspaceId, boards, spaces, now, cancellationToken);
            widgets.Add(new DashboardWidgetDto(
                w.Id,
                w.Title,
                w.Type.ToString(),
                DashboardWidgetFigures.ViewerConfig(scope, boards, spaces),
                w.Position.X,
                w.Position.Y,
                w.Position.W,
                w.Position.H,
                figures,
                DashboardWidgetFigures.MetricOf(w.Type, scope)));
        }

        var owner = DashboardOwnership.OwnerOf(dashboard);
        var ownerName = owner is { } id
            ? (await _actors.FindManyAsync([id], cancellationToken)).FirstOrDefault()?.Name
            : null;

        return Result<DashboardDetailDto>.Success(new DashboardDetailDto(
            dashboard.Id,
            dashboard.Name,
            dashboard.Visibility.ToString(),
            dashboard.Status.ToString(),
            owner,
            ownerName,
            owner == userId,
            dashboard.Version,
            dashboard.CreatedAt,
            dashboard.UpdatedAt,
            widgets));
    }
}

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
    private readonly DashboardOpener _opener;
    private readonly ICurrentRequestContext _requestContext;

    public GetDashboardQueryHandler(DashboardOpener opener, ICurrentRequestContext requestContext)
    {
        _opener = opener;
        _requestContext = requestContext;
    }

    public Task<Result<DashboardDetailDto>> Handle(GetDashboardQuery request, CancellationToken cancellationToken) =>
        _opener.OpenAsync(request.WorkspaceId, request.DashboardId, _requestContext.UserId, cancellationToken);
}

/// <summary>
/// Opens a dashboard for a named viewer: what the screen draws and what a file export holds. It reads nothing from the
/// request, so a worker building an export for the person who asked opens it exactly as that person's screen does.
/// </summary>
public sealed class DashboardOpener
{
    private readonly IReportingDbContext _context;
    private readonly IResourceVisibility _visibility;
    private readonly DashboardWidgetFigures _figures;
    private readonly IActorLookupService _actors;
    private readonly IDateTimeProvider _clock;

    public DashboardOpener(
        IReportingDbContext context,
        IResourceVisibility visibility,
        DashboardWidgetFigures figures,
        IActorLookupService actors,
        IDateTimeProvider clock)
    {
        _context = context;
        _visibility = visibility;
        _figures = figures;
        _actors = actors;
        _clock = clock;
    }

    public async Task<Result<DashboardDetailDto>> OpenAsync(Guid workspaceId, Guid dashboardId, Guid userId, CancellationToken cancellationToken)
    {
        var dashboard = await DashboardOwnership.OpenableBy(_context, workspaceId, userId)
            .AsNoTracking()
            .Include(d => d.Widgets)
            .FirstOrDefaultAsync(d => d.Id == dashboardId, cancellationToken)
            ?? throw DashboardOwnership.NotFound(dashboardId);

        IReadOnlyList<Guid> boards = [];
        IReadOnlyList<Guid> spaces = [];
        if (dashboard.Widgets.Count > 0)
        {
            boards = await _visibility.VisibleBoardIdsAsync(workspaceId, userId, cancellationToken);
            spaces = await _visibility.VisibleSpaceIdsAsync(workspaceId, userId, cancellationToken);
        }

        var now = _clock.UtcNow;
        var widgets = new List<DashboardWidgetDto>();
        foreach (var w in dashboard.Widgets.OrderBy(w => w.Position.Y).ThenBy(w => w.Position.X))
        {
            var scope = DashboardWidgetScope.Parse(w.Config.Value);
            var figures = await _figures.ComputeAsync(w.Type, scope, workspaceId, boards, spaces, now, cancellationToken);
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

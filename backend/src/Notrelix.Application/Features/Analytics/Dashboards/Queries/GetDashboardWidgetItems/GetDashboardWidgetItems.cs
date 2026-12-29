using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Analytics.Abstractions;
using Notrelix.Application.Features.Analytics.Dashboards.DTOs;
using Notrelix.Application.Features.Analytics.Dashboards.Services;
using Notrelix.Application.Features.Governance.Public.Visibility;
using Notrelix.Domain.Analytics.Dashboards;
using Notrelix.Domain.Analytics.Widgets;

namespace Notrelix.Application.Features.Analytics.Dashboards.Queries.GetDashboardWidgetItems;

/// <summary>
/// Lists the open Items behind one row of a workload widget: the Items assigned to <c>AssigneeId</c>, or the Items nobody is
/// assigned to when <c>Unassigned</c> is set. The dashboard is opened by the same rule as <c>GetDashboardQuery</c>; the list
/// covers only boards the viewer may read, so seeing a figure never grants an Item the viewer could not open. An unknown
/// dashboard or widget, and a widget of a kind that has no Item list, answer alike (NotFound).
/// </summary>
public sealed record GetDashboardWidgetItemsQuery(Guid WorkspaceId, Guid DashboardId, Guid WidgetId, Guid? AssigneeId, bool Unassigned)
    : IQuery<Result<WidgetItemsDto>>, IReadRequest, IWorkspaceRequest, IAuthenticatedRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ViewWorkspace;
    public ResourceRef? Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId, WorkspaceId);
}

public sealed class GetDashboardWidgetItemsQueryValidator : AbstractValidator<GetDashboardWidgetItemsQuery>
{
    public GetDashboardWidgetItemsQueryValidator()
    {
        RuleFor(x => x.WorkspaceId).NotEmpty();
        RuleFor(x => x.DashboardId).NotEmpty();
        RuleFor(x => x.WidgetId).NotEmpty();
        RuleFor(x => x).Must(x => x.AssigneeId.HasValue != x.Unassigned)
            .WithMessage("Give either an assignee or unassigned, not both and not neither.");
    }
}

public sealed class GetDashboardWidgetItemsQueryHandler : IRequestHandler<GetDashboardWidgetItemsQuery, Result<WidgetItemsDto>>
{
    private readonly IReportingDbContext _context;
    private readonly ICurrentRequestContext _requestContext;
    private readonly IResourceVisibility _visibility;
    private readonly DashboardWidgetFigures _figures;
    private readonly IDateTimeProvider _clock;

    public GetDashboardWidgetItemsQueryHandler(
        IReportingDbContext context,
        ICurrentRequestContext requestContext,
        IResourceVisibility visibility,
        DashboardWidgetFigures figures,
        IDateTimeProvider clock)
    {
        _context = context;
        _requestContext = requestContext;
        _visibility = visibility;
        _figures = figures;
        _clock = clock;
    }

    public async Task<Result<WidgetItemsDto>> Handle(GetDashboardWidgetItemsQuery request, CancellationToken cancellationToken)
    {
        var userId = _requestContext.UserId;
        var dashboard = await DashboardOwnership.OpenableBy(_context, request.WorkspaceId, userId)
            .AsNoTracking()
            .Include(d => d.Widgets)
            .FirstOrDefaultAsync(d => d.Id == request.DashboardId, cancellationToken)
            ?? throw DashboardOwnership.NotFound(request.DashboardId);

        var widget = dashboard.Widgets.FirstOrDefault(w => w.Id == request.WidgetId && w.Type == WidgetType.OpenItemsPerAssignee)
            ?? throw new NotFoundException(nameof(DashboardWidget), request.WidgetId);

        var boards = await _visibility.VisibleBoardIdsAsync(request.WorkspaceId, userId, cancellationToken);
        var spaces = await _visibility.VisibleSpaceIdsAsync(request.WorkspaceId, userId, cancellationToken);
        var items = await _figures.ItemsOfAsync(
            DashboardWidgetScope.Parse(widget.Config.Value),
            request.WorkspaceId,
            boards,
            spaces,
            request.Unassigned ? null : request.AssigneeId,
            _clock.UtcNow,
            cancellationToken);
        return Result<WidgetItemsDto>.Success(items);
    }
}

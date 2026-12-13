using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Analytics.Abstractions;
using Notrelix.Application.Features.Analytics.Dashboards.Services;

namespace Notrelix.Application.Features.Analytics.Schedules.Queries.ListReportSchedules;

/// <summary>The schedules of a dashboard the caller owns, soonest first. Anyone else's dashboard answers NotFound, like a made-up id.</summary>
public sealed record ListReportSchedulesQuery(Guid WorkspaceId, Guid DashboardId)
    : IQuery<Result<IReadOnlyList<ReportScheduleDto>>>, IReadRequest, IWorkspaceRequest, IAuthenticatedRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ViewWorkspace;
    public ResourceRef? Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId, WorkspaceId);
}

public sealed class ListReportSchedulesQueryHandler : IRequestHandler<ListReportSchedulesQuery, Result<IReadOnlyList<ReportScheduleDto>>>
{
    private readonly IReportingDbContext _context;
    private readonly ICurrentRequestContext _requestContext;

    public ListReportSchedulesQueryHandler(IReportingDbContext context, ICurrentRequestContext requestContext)
    {
        _context = context;
        _requestContext = requestContext;
    }

    public async Task<Result<IReadOnlyList<ReportScheduleDto>>> Handle(ListReportSchedulesQuery request, CancellationToken cancellationToken)
    {
        var owned = await DashboardOwnership.OwnedBy(_context, request.WorkspaceId, _requestContext.UserId)
            .AnyAsync(d => d.Id == request.DashboardId, cancellationToken);
        if (!owned) throw DashboardOwnership.NotFound(request.DashboardId);

        var rows = await _context.ReportSchedules.AsNoTracking()
            .Where(s => s.WorkspaceId == request.WorkspaceId && s.DashboardId == request.DashboardId)
            .OrderBy(s => s.NextRunAt)
            .ToListAsync(cancellationToken);
        return Result<IReadOnlyList<ReportScheduleDto>>.Success(rows.Select(ReportScheduleDto.From).ToList());
    }
}

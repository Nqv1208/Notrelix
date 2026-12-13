using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Analytics.Abstractions;
using Notrelix.Application.Features.Analytics.Dashboards.Exports;
using Notrelix.Application.Features.Analytics.Dashboards.Services;

namespace Notrelix.Application.Features.Analytics.Dashboards.Queries.GetDashboardExport;

/// <summary>
/// The state of an export job: queued, running, completed, failed or expired. Only the person who asked reads it; another member's
/// job, a job of another dashboard and one that does not exist are the same NotFound.
/// </summary>
public sealed record GetDashboardExportQuery(Guid WorkspaceId, Guid DashboardId, Guid ExportId)
    : IQuery<Result<DashboardExportDto>>, IReadRequest, IWorkspaceRequest, IAuthenticatedRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ViewWorkspace;
    public ResourceRef? Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId, WorkspaceId);
}

public sealed class GetDashboardExportQueryHandler : IRequestHandler<GetDashboardExportQuery, Result<DashboardExportDto>>
{
    private readonly IDashboardExportJobs _jobs;
    private readonly ICurrentRequestContext _requestContext;
    private readonly IDateTimeProvider _clock;

    public GetDashboardExportQueryHandler(IDashboardExportJobs jobs, ICurrentRequestContext requestContext, IDateTimeProvider clock)
    {
        _jobs = jobs;
        _requestContext = requestContext;
        _clock = clock;
    }

    public async Task<Result<DashboardExportDto>> Handle(GetDashboardExportQuery request, CancellationToken cancellationToken)
    {
        var job = await _jobs.FindAsync(request.WorkspaceId, request.DashboardId, request.ExportId, _requestContext.UserId, cancellationToken)
            ?? throw new NotFoundException("DashboardExport", request.ExportId);
        return Result<DashboardExportDto>.Success(DashboardExportDto.From(job, _clock.UtcNow));
    }
}

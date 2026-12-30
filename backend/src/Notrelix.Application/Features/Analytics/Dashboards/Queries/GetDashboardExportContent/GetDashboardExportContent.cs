using Notrelix.Application.Common.Storage;
using Notrelix.Application.Features.Analytics.Abstractions;
using Notrelix.Application.Features.Analytics.Dashboards.Exports;
using Notrelix.Application.Features.Analytics.Dashboards.Services;

namespace Notrelix.Application.Features.Analytics.Dashboards.Queries.GetDashboardExportContent;

/// <summary>
/// The file of a completed export: authorized on every call (the requester must still be a member who may open the dashboard),
/// for the person who asked only, and never after its expiry. The bytes are streamed by the API; no URL works without this check.
/// A job that is not completed, not the caller's or past its expiry is NotFound (the job read says expired).
/// </summary>
public sealed record GetDashboardExportContentQuery(Guid WorkspaceId, Guid DashboardId, Guid ExportId)
    : IQuery<DashboardExportContentDto>, IReadRequest, IWorkspaceRequest, IAuthenticatedRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ViewWorkspace;
    public ResourceRef? Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId, WorkspaceId);
}

public sealed class GetDashboardExportContentQueryHandler : IRequestHandler<GetDashboardExportContentQuery, DashboardExportContentDto>
{
    private readonly IReportingDbContext _context;
    private readonly IDashboardExportJobs _jobs;
    private readonly ICurrentRequestContext _requestContext;
    private readonly IStorageService _storage;
    private readonly IDateTimeProvider _clock;

    public GetDashboardExportContentQueryHandler(
        IReportingDbContext context, IDashboardExportJobs jobs, ICurrentRequestContext requestContext, IStorageService storage, IDateTimeProvider clock)
    {
        _context = context;
        _jobs = jobs;
        _requestContext = requestContext;
        _storage = storage;
        _clock = clock;
    }

    public async Task<DashboardExportContentDto> Handle(GetDashboardExportContentQuery request, CancellationToken cancellationToken)
    {
        var userId = _requestContext.UserId;
        var job = await _jobs.FindAsync(request.WorkspaceId, request.DashboardId, request.ExportId, userId, cancellationToken)
            ?? throw new NotFoundException("DashboardExport", request.ExportId);
        if (!job.IsDownloadableAt(_clock.UtcNow)) throw new NotFoundException("DashboardExportFile", request.ExportId);

        // Authorization is checked again at download: a dashboard taken back to private, archived by its owner or deleted closes the file.
        var openable = await DashboardOwnership.OpenableBy(_context, request.WorkspaceId, userId)
            .AnyAsync(d => d.Id == request.DashboardId, cancellationToken);
        if (!openable) throw new NotFoundException("DashboardExportFile", request.ExportId);

        var content = await _storage.OpenReadAsync(job.StorageKey!, cancellationToken)
            ?? throw new NotFoundException("DashboardExportFile", request.ExportId);
        return new DashboardExportContentDto(content, job.FileName ?? "dashboard.csv", DashboardExports.ContentType, job.SizeBytes);
    }
}

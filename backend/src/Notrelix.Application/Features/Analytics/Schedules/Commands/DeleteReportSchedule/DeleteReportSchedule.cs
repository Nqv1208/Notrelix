using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Analytics.Abstractions;

namespace Notrelix.Application.Features.Analytics.Schedules.Commands.DeleteReportSchedule;

/// <summary>Stops a schedule the caller owns. A schedule of someone else's dashboard, and one that does not exist, are the same NotFound. Files already cut stay until they expire.</summary>
public sealed record DeleteReportScheduleCommand(Guid WorkspaceId, Guid DashboardId, Guid ScheduleId)
    : ICommand<Result>, IWriteRequest, IAuthenticatedRequest, IWorkspaceRequest, IRequirePermission, IRequireVerifiedEmail
{
    Guid IWorkspaceRequest.WorkspaceId => WorkspaceId;
    PermissionAction IRequirePermission.Action => PermissionAction.ViewWorkspace;
    ResourceRef IRequirePermission.Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId, WorkspaceId);
}

public sealed class DeleteReportScheduleCommandHandler : IRequestHandler<DeleteReportScheduleCommand, Result>
{
    private readonly IReportingDbContext _context;
    private readonly ICurrentRequestContext _requestContext;

    public DeleteReportScheduleCommandHandler(IReportingDbContext context, ICurrentRequestContext requestContext)
    {
        _context = context;
        _requestContext = requestContext;
    }

    public async Task<Result> Handle(DeleteReportScheduleCommand request, CancellationToken cancellationToken)
    {
        var schedule = await _context.ReportSchedules.FirstOrDefaultAsync(
            s => s.Id == request.ScheduleId && s.WorkspaceId == request.WorkspaceId && s.DashboardId == request.DashboardId
                 && s.OwnerUserId == _requestContext.UserId,
            cancellationToken) ?? throw new NotFoundException("ReportSchedule", request.ScheduleId);
        _context.ReportSchedules.Remove(schedule);
        return Result.Success();
    }
}

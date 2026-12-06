using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Analytics.Abstractions;
using Notrelix.Application.Features.Analytics.Dashboards.Services;
using Notrelix.Domain.Analytics.Dashboards;

namespace Notrelix.Application.Features.Analytics.Dashboards.Commands.ChangeDashboardVisibility;

/// <summary>
/// Shares a dashboard the caller owns with the whole Workspace, or takes it back to private. Making it Workspace-visible
/// needs <c>ManageDashboards</c> (Owner and Admin by default); going back to Private needs only that the caller owns it, so a
/// demoted admin can always withdraw what they shared. <c>Public</c> is not reachable. Sharing widens who may open the
/// dashboard, never what its widgets count: each viewer's figures come from the boards that viewer may read.
/// </summary>
public record ChangeDashboardVisibilityCommand(Guid WorkspaceId, Guid DashboardId, DashboardVisibility Visibility, long ExpectedVersion)
    : ICommand<Result>, IWriteRequest, IAuthenticatedRequest, IWorkspaceRequest, IRequirePermission, IRequireVerifiedEmail, IExpectedVersionRequest
{
    public PermissionAction Action => Visibility == DashboardVisibility.Workspace ? PermissionAction.ManageDashboards : PermissionAction.ViewWorkspace;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId, WorkspaceId);
    ResourceRef IExpectedVersionRequest.Resource => ResourceRef.Create(ResourceKind.Create("analytics.dashboard"), DashboardId, WorkspaceId);
}

public class ChangeDashboardVisibilityCommandHandler : IRequestHandler<ChangeDashboardVisibilityCommand, Result>
{
    private readonly IReportingDbContext _context;
    private readonly ICurrentRequestContext _requestContext;
    private readonly IDateTimeProvider _dateTimeProvider;

    public ChangeDashboardVisibilityCommandHandler(
        IReportingDbContext context,
        ICurrentRequestContext requestContext,
        IDateTimeProvider dateTimeProvider)
    {
        _context = context;
        _requestContext = requestContext;
        _dateTimeProvider = dateTimeProvider;
    }

    public async Task<Result> Handle(ChangeDashboardVisibilityCommand request, CancellationToken cancellationToken)
    {
        var userId = _requestContext.UserId;
        var dashboard = await DashboardOwnership.OwnedBy(_context, request.WorkspaceId, userId)
            .FirstOrDefaultAsync(d => d.Id == request.DashboardId, cancellationToken)
            ?? throw DashboardOwnership.NotFound(request.DashboardId);

        dashboard.ChangeVisibility(request.Visibility, userId, _dateTimeProvider.UtcNow);
        return Result.Success();
    }
}

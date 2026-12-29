using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Analytics.Abstractions;
using Notrelix.Application.Features.Analytics.Dashboards.Services;
using Notrelix.Domain.Analytics.Dashboards;

namespace Notrelix.Application.Features.Analytics.Dashboards.Commands.DuplicateDashboard;

/// <summary>
/// Copies the configuration of a dashboard the caller may open into a new private dashboard the caller owns: the widgets
/// with their configs and positions, no figures or snapshots. A widget over a board the caller cannot read is copied as it
/// is and shows as denied when the copy is opened (the read already narrows every widget to the viewer's boards). The
/// original is not changed. A dashboard the caller may not open is answered like a made-up id. A retry under the same
/// Idempotency-Key returns the copy the first attempt made.
/// </summary>
[IdempotencyOperation("analytics.dashboard.duplicate-dashboard.v1")]
public record DuplicateDashboardCommand(Guid WorkspaceId, Guid DashboardId, string Name)
    : ICommand<Result<Guid>>, IWriteRequest, IAuthenticatedRequest, IWorkspaceRequest, IRequirePermission, IRequireVerifiedEmail, IIdempotentRequest
{
    Guid IWorkspaceRequest.WorkspaceId => WorkspaceId;
    PermissionAction IRequirePermission.Action => PermissionAction.ViewWorkspace;
    ResourceRef IRequirePermission.Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId, WorkspaceId);
}

public class DuplicateDashboardCommandHandler : IRequestHandler<DuplicateDashboardCommand, Result<Guid>>
{
    private readonly IReportingDbContext _context;
    private readonly ICurrentRequestContext _requestContext;
    private readonly IDateTimeProvider _dateTimeProvider;

    public DuplicateDashboardCommandHandler(
        IReportingDbContext context,
        ICurrentRequestContext requestContext,
        IDateTimeProvider dateTimeProvider)
    {
        _context = context;
        _requestContext = requestContext;
        _dateTimeProvider = dateTimeProvider;
    }

    public async Task<Result<Guid>> Handle(DuplicateDashboardCommand request, CancellationToken cancellationToken)
    {
        var userId = _requestContext.UserId;
        var source = await DashboardOwnership.OpenableBy(_context, request.WorkspaceId, userId)
            .Include(d => d.Widgets)
            .FirstOrDefaultAsync(d => d.Id == request.DashboardId, cancellationToken)
            ?? throw DashboardOwnership.NotFound(request.DashboardId);

        var copy = Dashboard.Duplicate(source, request.Name, userId, _dateTimeProvider.UtcNow);
        _context.Dashboards.Add(copy);
        return Result<Guid>.Success(copy.Id);
    }
}

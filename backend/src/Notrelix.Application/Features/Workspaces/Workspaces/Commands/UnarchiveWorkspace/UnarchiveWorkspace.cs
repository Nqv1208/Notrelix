using Notrelix.Application.Common.Auditing;
using Notrelix.Application.Features.Workspaces.Audit;
using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Workspaces.Abstractions;
using Notrelix.Application.Features.Workspaces.Public.Lifecycle;

namespace Notrelix.Application.Features.Workspaces.Workspaces.Commands.UnarchiveWorkspace;

public record UnarchiveWorkspaceCommand(
    Guid WorkspaceId,
    long ExpectedVersion
) : ICommand<Result>, IWriteRequest, IAuthenticatedRequest, IWorkspaceRequest, IRequirePermission, IExpectedVersionRequest, IWorkspaceLifecycleRequest
{
    public PermissionAction Action => PermissionAction.ManageWorkspace;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId, WorkspaceId);
    long IExpectedVersionRequest.ExpectedVersion => ExpectedVersion;
    ResourceRef IExpectedVersionRequest.Resource => Resource;
}

public class UnarchiveWorkspaceCommandHandler : IRequestHandler<UnarchiveWorkspaceCommand, Result>
{
    private readonly IWorkspaceDbContext _context;
    private readonly ICurrentRequestContext _requestContext;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly IAccessChangeSignal _access;

    private readonly IAuditService _audit;
    public UnarchiveWorkspaceCommandHandler(IWorkspaceDbContext context, ICurrentRequestContext requestContext, IDateTimeProvider dateTimeProvider, IAccessChangeSignal access, IAuditService audit)
    {
        _audit = audit;
        _access = access;
        _context = context;
        _requestContext = requestContext;
        _dateTimeProvider = dateTimeProvider;
    }

    public async Task<Result> Handle(UnarchiveWorkspaceCommand request, CancellationToken ct)
    {
        var workspace = await _context.Workspaces
            .FirstOrDefaultAsync(w => w.Id == request.WorkspaceId, ct);

        if (workspace is null)
            throw new NotFoundException(nameof(Workspace), request.WorkspaceId);

        var previousStatus = workspace.Status;
        workspace.Unarchive(_requestContext.UserId, _dateTimeProvider.UtcNow);
        if (previousStatus != workspace.Status)
        {
            await WorkspaceChangeAudit.RecordAsync(
                _audit, workspace.Id, _requestContext.UserId, WorkspaceChangeAudit.WorkspaceUnarchived,
                WorkspaceChangeAudit.WorkspaceTarget(workspace.Id), null, null,
                new { status = previousStatus.ToString() }, new { status = workspace.Status.ToString() }, ct);
        }
        // Live typing and presence subscriptions learn the new state now, not at the next periodic pass.
        _access.Workspace(request.WorkspaceId);
        return Result.Success();
    }
}

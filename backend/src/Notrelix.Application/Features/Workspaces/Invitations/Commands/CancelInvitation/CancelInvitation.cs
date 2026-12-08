using global::Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Workspaces.Abstractions;
using Notrelix.Application.Features.Workspaces.Audit;

namespace Notrelix.Application.Features.Workspaces.Invitations.Commands.CancelInvitation;

public record CancelInvitationCommand(
    Guid WorkspaceId,
    Guid InvitationId
) : ICommand<Result>, IWriteRequest, IAuthenticatedRequest, IWorkspaceRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.InviteMember;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId, WorkspaceId);
}

public class CancelInvitationCommandHandler : IRequestHandler<CancelInvitationCommand, Result>
{
    private readonly IWorkspaceDbContext _context;
    private readonly ICurrentRequestContext _requestContext;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly IAuditService _audit;

    public CancelInvitationCommandHandler(
        IWorkspaceDbContext context,
        ICurrentRequestContext requestContext,
        IDateTimeProvider dateTimeProvider,
        IAuditService audit)
    {
        _context = context;
        _requestContext = requestContext;
        _dateTimeProvider = dateTimeProvider;
        _audit = audit;
    }

    public async Task<Result> Handle(CancelInvitationCommand request, CancellationToken ct)
    {
        var invitation = await _context.WorkspaceInvitations
            .FirstOrDefaultAsync(i => i.Id == request.InvitationId && i.WorkspaceId == request.WorkspaceId, ct);

        if (invitation is null)
            throw new NotFoundException(nameof(WorkspaceInvitation), request.InvitationId);

        // Only a pending invitation changes: a cancel of one already accepted, declined, revoked or expired writes no row.
        var before = invitation.Status;
        var now = _dateTimeProvider.UtcNow;
        if (now >= invitation.ExpiresAt)
            invitation.Expire(now);
        else
            invitation.Revoke(_requestContext.UserId, now);

        if (before == WorkspaceInvitationStatus.Pending && invitation.Status != before)
        {
            // A pending invitation past its expiry ends as Expired, and the row says so.
            await WorkspaceChangeAudit.RecordAsync(
                _audit, request.WorkspaceId, _requestContext.UserId, WorkspaceChangeAudit.InvitationCancelled,
                WorkspaceChangeAudit.WorkspaceTarget(request.WorkspaceId), "Invitation", invitation.Id,
                new { status = before.ToString() }, new { status = invitation.Status.ToString() }, ct);
        }

        return Result.Success();
    }
}

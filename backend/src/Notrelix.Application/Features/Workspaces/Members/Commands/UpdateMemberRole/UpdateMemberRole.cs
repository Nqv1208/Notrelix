using global::Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Billing.Public.Seats;
using Notrelix.Application.Features.Workspaces.Abstractions;
using Notrelix.Application.Features.Workspaces.Audit;
using Notrelix.Application.Features.Workspaces.Members.Services;
using Notrelix.Domain.Workspaces.Rules;

namespace Notrelix.Application.Features.Workspaces.Members.Commands.UpdateMemberRole;

/// <summary>
/// Changes one member's role. Guarded by the target member's expected version, so two admins who both
/// read the member cannot overwrite each other: the second write finds the version moved and is refused.
/// A change between Guest and any other role takes a seat of the other kind, so Billing decides it like a new person.
/// </summary>
public record UpdateMemberRoleCommand(
    Guid WorkspaceId,
    Guid UserId,
    WorkspaceRole Role,
    long ExpectedVersion
) : ICommand<Result>, IWriteRequest, IAuthenticatedRequest, IWorkspaceRequest, IRequirePermission, IExpectedVersionRequest
{
    public PermissionAction Action => PermissionAction.ChangeMemberRole;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId, WorkspaceId);
    long IExpectedVersionRequest.ExpectedVersion => ExpectedVersion;
    // The concurrency authority is the target WorkspaceMember; authorization stays on the Workspace.
    ResourceRef IExpectedVersionRequest.Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace-member"), UserId, WorkspaceId);
}

public class UpdateMemberRoleCommandHandler : IRequestHandler<UpdateMemberRoleCommand, Result>
{
    private readonly IWorkspaceDbContext _context;
    private readonly ICurrentRequestContext _requestContext;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly IWorkspaceGrantProjectionService _grantProjection;
    private readonly IWorkspaceOwnerUpdateLocker _locker;

    private readonly IAccessChangeSignal _access;
    private readonly IAuditService _audit;
    private readonly IBillingSeatGate _seatGate;

    public UpdateMemberRoleCommandHandler(
        IWorkspaceDbContext context,
        ICurrentRequestContext requestContext,
        IDateTimeProvider dateTimeProvider,
        IWorkspaceGrantProjectionService grantProjection,
        IWorkspaceOwnerUpdateLocker locker,
        IAccessChangeSignal access,
        IAuditService audit,
        IBillingSeatGate seatGate)
    {
        _seatGate = seatGate;
        _audit = audit;
        _access = access;
        _context = context;
        _requestContext = requestContext;
        _dateTimeProvider = dateTimeProvider;
        _grantProjection = grantProjection;
        _locker = locker;
    }

    public async Task<Result> Handle(UpdateMemberRoleCommand request, CancellationToken ct)
    {
        var workspace = await _locker.LockWorkspaceAsync(request.WorkspaceId, ct);

        if (workspace is null)
            throw new NotFoundException(nameof(Workspace), request.WorkspaceId);

        var member = await _context.WorkspaceMembers
            .FirstOrDefaultAsync(m => m.WorkspaceId == workspace.Id && m.UserId == request.UserId, ct);

        if (member is null)
            throw new NotFoundException("WorkspaceMember", request.UserId);

        var activeOwnerCount = await _context.WorkspaceMembers
            .CountAsync(m => m.WorkspaceId == workspace.Id && m.Role == WorkspaceRole.Owner && m.Status == WorkspaceMemberStatus.Active, ct);

        var previousRole = member.Role;
        member.ChangeRole(request.Role, _requestContext.UserId, activeOwnerCount, _dateTimeProvider.UtcNow);

        // The Domain has accepted the change; it is refused as a whole when the other kind of seat is not free. The change is
        // not saved yet, so the usage Billing counts is the one before it.
        var asGuest = WorkspaceMemberRules.TakesGuestSeat(member.Role);
        if (asGuest != WorkspaceMemberRules.TakesGuestSeat(previousRole))
        {
            var seat = await _seatGate.AdmitAsync(workspace.AccountId, workspace.Id, request.UserId, asGuest, ct);
            if (!seat.IsAllowed)
                throw MemberSeatRefusal.Of(seat, asGuest);
        }

        if (previousRole != member.Role)
        {
            await WorkspaceChangeAudit.RecordAsync(
                _audit,
                workspace.Id,
                _requestContext.UserId,
                WorkspaceChangeAudit.MemberRoleChanged,
                WorkspaceChangeAudit.WorkspaceTarget(workspace.Id),
                "User",
                request.UserId,
                new { role = previousRole.ToString() },
                new { role = member.Role.ToString() },
                ct);
        }

        await _grantProjection.SyncWorkspaceMemberGrantAsync(
            workspace.AccountId,
            workspace.Id,
            request.UserId,
            request.Role,
            _dateTimeProvider.UtcNow,
            ct);

        _access.WorkspacePerson(request.WorkspaceId, request.UserId);
        return Result.Success();
    }
}

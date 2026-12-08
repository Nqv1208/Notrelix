using Notrelix.Application.Common.Auditing;
using Notrelix.Application.Features.Workspaces.Audit;
using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Identity.Public.ApiTokens;
using Notrelix.Application.Features.Workspaces.Abstractions;
using Notrelix.Application.Features.Workspaces.Members.Services;
using Notrelix.Domain.Workspaces.Rules;

namespace Notrelix.Application.Features.Workspaces.Members.Commands.SuspendMember;

/// <summary>
/// Suspends one member. Guarded by the target member's expected version, so a decision made on a stale view of the
/// member (already changed by someone else) is refused instead of overwriting that change.
/// </summary>
public record SuspendMemberCommand(
    Guid WorkspaceId,
    Guid UserId,
    long ExpectedVersion
) : ICommand<Result>, IWriteRequest, IAuthenticatedRequest, IWorkspaceRequest, IRequirePermission, IExpectedVersionRequest
{
    public PermissionAction Action => PermissionAction.RemoveMember;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId, WorkspaceId);
    long IExpectedVersionRequest.ExpectedVersion => ExpectedVersion;
    // The concurrency authority is the target WorkspaceMember; authorization stays on the Workspace.
    ResourceRef IExpectedVersionRequest.Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace-member"), UserId, WorkspaceId);
}

public class SuspendMemberCommandHandler : IRequestHandler<SuspendMemberCommand, Result>
{
    private readonly IWorkspaceDbContext _context;
    private readonly ICurrentRequestContext _requestContext;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly IWorkspaceGrantProjectionService _grantProjection;
    private readonly IWorkspaceOwnerUpdateLocker _locker;

    private readonly IAccessChangeSignal _access;
    private readonly IIdentityApiTokens _apiTokens;
    private readonly IAuditService _audit;

    public SuspendMemberCommandHandler(IWorkspaceDbContext context, ICurrentRequestContext requestContext, IDateTimeProvider dateTimeProvider, IWorkspaceGrantProjectionService grantProjection, IWorkspaceOwnerUpdateLocker locker, IAccessChangeSignal access, IIdentityApiTokens apiTokens, IAuditService audit)
    {
        _audit = audit;
        _apiTokens = apiTokens;
        _access = access;
        _context = context;
        _requestContext = requestContext;
        _dateTimeProvider = dateTimeProvider;
        _grantProjection = grantProjection;
        _locker = locker;
    }

    public async Task<Result> Handle(SuspendMemberCommand request, CancellationToken ct)
    {
        var workspace = await _locker.LockWorkspaceAsync(request.WorkspaceId, ct);

        if (workspace is null)
            throw new NotFoundException(nameof(Workspace), request.WorkspaceId);

        var member = await _context.WorkspaceMembers
            .FirstOrDefaultAsync(m => m.WorkspaceId == request.WorkspaceId && m.UserId == request.UserId, ct);

        if (member is null)
            throw new NotFoundException("WorkspaceMember", request.UserId);

        WorkspaceMemberRules.EnsureActorIsNotTarget(_requestContext.UserId, member.UserId);

        var actorRole = await WorkspaceActorRoleLookup.GetActiveActorRoleAsync(
            _context, request.WorkspaceId, _requestContext.UserId, ct);
        WorkspaceMemberRules.EnsureActorCanActOnMember(actorRole, member.Role);

        var activeOwnerCount = await _context.WorkspaceMembers
            .CountAsync(m => m.WorkspaceId == request.WorkspaceId && m.Role == WorkspaceRole.Owner && m.Status == WorkspaceMemberStatus.Active, ct);

        var previousStatus = member.Status;
        member.Suspend(_requestContext.UserId, _dateTimeProvider.UtcNow, activeOwnerCount);
        if (previousStatus != member.Status)
        {
            await WorkspaceChangeAudit.RecordAsync(
                _audit,
                request.WorkspaceId,
                _requestContext.UserId,
                WorkspaceChangeAudit.MemberSuspended,
                WorkspaceChangeAudit.WorkspaceTarget(request.WorkspaceId),
                "User",
                request.UserId,
                new { status = previousStatus.ToString(), role = member.Role.ToString() },
                new { status = member.Status.ToString(), role = member.Role.ToString() },
                ct);
        }

        await _grantProjection.RevokeWorkspaceMemberGrantAsync(
            workspace.AccountId,
            request.WorkspaceId,
            request.UserId,
            _dateTimeProvider.UtcNow,
            ct);

        // The person's API tokens in this workspace stop with the suspension, in the same transaction.
        await _apiTokens.RevokeForMemberAsync(
            request.UserId, request.WorkspaceId, _requestContext.UserId, MemberAccessEnd.Suspended, ct);

        _access.WorkspacePerson(request.WorkspaceId, request.UserId);
        return Result.Success();
    }
}

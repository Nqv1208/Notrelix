using Notrelix.Application.Common.Auditing;
using Notrelix.Application.Features.Workspaces.Audit;
using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Workspaces.Abstractions;

namespace Notrelix.Application.Features.Workspaces.Teams.Commands.RemoveTeamMember;

public record RemoveTeamMemberCommand(
    Guid WorkspaceId,
    Guid TeamId,
    Guid UserId,
    long ExpectedVersion
) : ICommand<Result>, IWriteRequest, IAuthenticatedRequest, IWorkspaceRequest, IRequirePermission, IExpectedVersionRequest
{
    // GOV-028: Team composition is managed by workspace Owners/Admins.
    public PermissionAction Action => PermissionAction.ManageTeams;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId, WorkspaceId);
    // The concurrency authority is the Team aggregate; authorization stays on the Workspace (GOV-028).
    ResourceRef IExpectedVersionRequest.Resource => ResourceRef.Create(ResourceKind.Create("workspaces.team"), TeamId, WorkspaceId);
}

public class RemoveTeamMemberCommandHandler : IRequestHandler<RemoveTeamMemberCommand, Result>
{
    private readonly IWorkspaceDbContext _context;
    private readonly ICurrentRequestContext _requestContext;
    private readonly IDateTimeProvider _dateTimeProvider;

    private readonly IAccessChangeSignal _access;

    private readonly IAuditService _audit;
    public RemoveTeamMemberCommandHandler(IWorkspaceDbContext context, ICurrentRequestContext requestContext, IDateTimeProvider dateTimeProvider, IAccessChangeSignal access, IAuditService audit)
    {
        _audit = audit;
        _access = access;
        _context = context;
        _requestContext = requestContext;
        _dateTimeProvider = dateTimeProvider;
    }

    public async Task<Result> Handle(RemoveTeamMemberCommand request, CancellationToken ct)
    {
        var team = await _context.Teams
            .Include(t => t.Members) // the Team aggregate needs its members to apply member rules
            .FirstOrDefaultAsync(t => t.Id == request.TeamId && t.WorkspaceId == request.WorkspaceId, ct);

        if (team is null)
            throw new NotFoundException(nameof(Team), request.TeamId);

        var previousRole = team.Members.FirstOrDefault(m => m.UserId == request.UserId && m.Status == TeamMemberStatus.Active)?.Role;
        team.RemoveMember(request.UserId, _requestContext.UserId, _dateTimeProvider.UtcNow);
        if (previousRole is { } before)
        {
            await WorkspaceChangeAudit.RecordAsync(
                _audit, request.WorkspaceId, _requestContext.UserId, WorkspaceChangeAudit.TeamMemberRemoved,
                ResourceRef.Create(ResourceKind.Create(WorkspaceChangeAudit.TeamKind), request.TeamId, request.WorkspaceId), "User", request.UserId,
                new { role = before.ToString() }, null, ct);
        }
        _access.WorkspacePerson(request.WorkspaceId, request.UserId);
        return Result.Success();
    }
}

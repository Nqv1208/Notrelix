using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Workspaces.Audit;
using Notrelix.Application.Features.Workspaces.Abstractions;

namespace Notrelix.Application.Features.Workspaces.Settings.Commands.UpdateApiTokenPolicy;

/// <summary>
/// Sets or removes the workspace's cap on API token lifetime. Owner only: the permission is
/// <c>ManageApiTokens</c>, which the role baseline grants to the Owner alone, not the general settings action.
/// </summary>
public record UpdateApiTokenPolicyCommand(
    Guid WorkspaceId,
    int? MaxLifetimeDays,
    long ExpectedVersion
) : ICommand<Result>, IWriteRequest, IAuthenticatedRequest, IWorkspaceRequest, IRequirePermission, IExpectedVersionRequest
{
    public PermissionAction Action => PermissionAction.ManageApiTokens;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId, WorkspaceId);
    long IExpectedVersionRequest.ExpectedVersion => ExpectedVersion;
    ResourceRef IExpectedVersionRequest.Resource => Resource;
}

public class UpdateApiTokenPolicyCommandHandler : IRequestHandler<UpdateApiTokenPolicyCommand, Result>
{
    private readonly IWorkspaceDbContext _context;
    private readonly ICurrentRequestContext _requestContext;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly IAuditService _auditService;

    public UpdateApiTokenPolicyCommandHandler(IWorkspaceDbContext context, ICurrentRequestContext requestContext, IDateTimeProvider dateTimeProvider, IAuditService auditService)
    {
        _context = context;
        _requestContext = requestContext;
        _dateTimeProvider = dateTimeProvider;
        _auditService = auditService;
    }

    public async Task<Result> Handle(UpdateApiTokenPolicyCommand request, CancellationToken ct)
    {
        var workspace = await _context.Workspaces
            .FirstOrDefaultAsync(w => w.Id == request.WorkspaceId, ct);

        if (workspace is null)
            throw new NotFoundException(nameof(Workspace), request.WorkspaceId);

        var before = workspace.Settings.ApiTokenMaxLifetimeDays;
        var versionBefore = workspace.Version;
        workspace.UpdateSettings(
            workspace.Settings.WithApiTokenMaxLifetimeDays(request.MaxLifetimeDays),
            _requestContext.UserId,
            _dateTimeProvider.UtcNow);

        // An unchanged cap writes nothing. Removing a cap or lengthening it loosens the policy, so it is a warning.
        if (workspace.Version != versionBefore)
        {
            var after = workspace.Settings.ApiTokenMaxLifetimeDays;
            var loosened = after is null ? before is not null : before is not null && after > before;
            await WorkspaceChangeAudit.RecordAsync(
                _auditService, workspace.Id, _requestContext.UserId, WorkspaceChangeAudit.WorkspaceApiTokenPolicyChanged,
                WorkspaceChangeAudit.WorkspaceTarget(workspace.Id), null, null,
                new { apiTokenMaxLifetimeDays = before }, new { apiTokenMaxLifetimeDays = after }, ct,
                loosened ? AuditSeverity.Warning : AuditSeverity.Info);
        }

        return Result.Success();
    }
}

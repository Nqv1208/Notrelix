using global::Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Accounts.Public.Security;
using Notrelix.Application.Features.Workspaces.Abstractions;

namespace Notrelix.Application.Features.Workspaces.Settings.Queries.GetWorkspaceSettings;

public record GetWorkspaceSettingsQuery(
    Guid WorkspaceId
) : IQuery<Result<WorkspaceSettingsDto>>, IAuthenticatedRequest, IReadRequest, IWorkspaceRequest, IRequirePermission
{
    PermissionAction IRequirePermission.Action => PermissionAction.ViewWorkspace;
    ResourceRef IRequirePermission.Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId, WorkspaceId);
}

public record WorkspaceSettingsDto(
    bool AllowPublicSharing,
    bool EnforceMfa,
    bool AllowGuestInvites,
    string DefaultMemberRole,
    int InvitationExpiryDays,
    int? GuestDefaultExpiryDays,
    string? Size = null,
    string? Language = null,
    // What the workspace's boards inherit: the chosen value, else the default.
    string TimeZone = "Asia/Ho_Chi_Minh",
    string WeekStart = "monday",
    // Null when the workspace sets no cap on API token lifetime.
    int? ApiTokenMaxLifetimeDays = null
);

public class GetWorkspaceSettingsQueryHandler : IRequestHandler<GetWorkspaceSettingsQuery, Result<WorkspaceSettingsDto>>
{
    private readonly IWorkspaceDbContext _context;
    private readonly IAccountSecurityPolicyFacts _securityPolicy;

    public GetWorkspaceSettingsQueryHandler(IWorkspaceDbContext context, IAccountSecurityPolicyFacts securityPolicy)
    {
        _context = context;
        _securityPolicy = securityPolicy;
    }

    public async Task<Result<WorkspaceSettingsDto>> Handle(GetWorkspaceSettingsQuery request, CancellationToken ct)
    {
        var workspace = await _context.Workspaces
            .AsNoTracking()
            .FirstOrDefaultAsync(w => w.Id == request.WorkspaceId, ct);

        if (workspace is null)
            throw new NotFoundException(nameof(Workspace), request.WorkspaceId);

        var s = workspace.Settings;
        return Result<WorkspaceSettingsDto>.Success(new WorkspaceSettingsDto(
            s.AllowPublicSharing,
            // Read-only here: the Account owns the requirement.
            await _securityPolicy.IsMfaRequiredAsync(workspace.AccountId, ct),
            s.AllowGuestInvites,
            s.DefaultMemberRole.ToString(),
            s.InvitationExpiryDays,
            s.GuestDefaultExpiryDays,
            s.Size,
            s.Language,
            s.TimeZone ?? WorkspaceProfile.DefaultTimeZone,
            s.WeekStart ?? WorkspaceProfile.DefaultWeekStart,
            s.ApiTokenMaxLifetimeDays));
    }
}

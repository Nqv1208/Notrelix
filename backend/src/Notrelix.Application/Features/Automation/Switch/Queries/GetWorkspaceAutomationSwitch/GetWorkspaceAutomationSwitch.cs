using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Automation.Abstractions;

namespace Notrelix.Application.Features.Automation.Switch.Queries.GetWorkspaceAutomationSwitch;

/// <summary>UC-AUT-N06: whether automation of the workspace is paused, for the banner and the switch. Needs ManageAutomation, as the rule list does.</summary>
public sealed record GetWorkspaceAutomationSwitchQuery(Guid WorkspaceId)
    : IQuery<Result<WorkspaceAutomationSwitchDto>>, IAuthenticatedRequest, IReadRequest, IWorkspaceRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ManageAutomation;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId, WorkspaceId);
}

public sealed class GetWorkspaceAutomationSwitchQueryHandler
    : IRequestHandler<GetWorkspaceAutomationSwitchQuery, Result<WorkspaceAutomationSwitchDto>>
{
    private readonly IAutomationDbContext _context;

    public GetWorkspaceAutomationSwitchQueryHandler(IAutomationDbContext context) => _context = context;

    public async Task<Result<WorkspaceAutomationSwitchDto>> Handle(
        GetWorkspaceAutomationSwitchQuery request, CancellationToken cancellationToken)
    {
        var row = await _context.WorkspaceAutomationSwitches
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.WorkspaceId == request.WorkspaceId, cancellationToken);
        return Result<WorkspaceAutomationSwitchDto>.Success(WorkspaceAutomationSwitchDto.From(row));
    }
}

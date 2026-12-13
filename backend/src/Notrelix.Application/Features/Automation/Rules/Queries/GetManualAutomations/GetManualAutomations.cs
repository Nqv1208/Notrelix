using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Automation.Abstractions;
using Notrelix.Application.Features.Automation.DTOs;
using Notrelix.Application.Features.Automation.Ports.WorkManagement;

namespace Notrelix.Application.Features.Automation.Rules.Queries.GetManualAutomations;

/// <summary>
/// UC-AUT-B06: the active manual rules a person can run on one item, for the item's Run list. Anyone who can edit
/// the item reads it (rule management is not needed to press Run); only the id and name are returned, never the
/// rule's actions or runner. The item must be on the named board of the caller's workspace.
/// </summary>
public record GetManualAutomationsQuery(Guid BoardId, Guid BoardItemId)
    : IQuery<Result<IReadOnlyList<ManualAutomationRuleDto>>>, IAuthenticatedRequest, IReadRequest, IResourceScopedRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.UpdateItem;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("work-management.board-item"), BoardItemId);
}

public sealed class GetManualAutomationsQueryHandler : IRequestHandler<GetManualAutomationsQuery, Result<IReadOnlyList<ManualAutomationRuleDto>>>
{
    private readonly IAutomationDbContext _context;
    private readonly ICurrentRequestContext _requestContext;
    private readonly IWorkActionPort _workActions;

    public GetManualAutomationsQueryHandler(IAutomationDbContext context, ICurrentRequestContext requestContext, IWorkActionPort workActions)
    {
        _context = context;
        _requestContext = requestContext;
        _workActions = workActions;
    }

    public async Task<Result<IReadOnlyList<ManualAutomationRuleDto>>> Handle(GetManualAutomationsQuery request, CancellationToken cancellationToken)
    {
        var workspaceId = _requestContext.RequireWorkspaceId();
        await _workActions.EnsureItemOnBoardAsync(
            request.BoardItemId, request.BoardId,
            new AutomationPrincipal(_requestContext.RequireAccountId(), _requestContext.UserId, workspaceId),
            cancellationToken);

        var rules = await _context.AutomationRules.AsNoTracking()
            .Where(rule => rule.WorkspaceId == workspaceId && rule.BoardId == request.BoardId
                && rule.Status == AutomationRuleStatus.Active)
            .OrderBy(rule => rule.Name)
            .ToListAsync(cancellationToken);

        IReadOnlyList<ManualAutomationRuleDto> manual = rules
            .Where(rule => rule.Configuration.Trigger.Type == "Manual")
            .Select(rule => new ManualAutomationRuleDto(rule.Id, rule.Name))
            .ToList();
        return Result<IReadOnlyList<ManualAutomationRuleDto>>.Success(manual);
    }
}

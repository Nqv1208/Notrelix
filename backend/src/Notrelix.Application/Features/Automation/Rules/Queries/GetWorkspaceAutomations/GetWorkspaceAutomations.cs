using System.Text.Json;
using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Automation.Abstractions;
using Notrelix.Application.Features.Automation.DTOs;
using Notrelix.Application.Features.Automation.Executions.Queries.GetAutomationExecutions;
using Notrelix.Application.Features.Automation.Rules.Services;

namespace Notrelix.Application.Features.Automation.Rules.Queries.GetWorkspaceAutomations;

/// <summary>
/// AUT-020/AUT-029: a Rule's configuration (webhook path, targets) is automation
/// management data, so listing Rules needs the same permission that manages them
/// (ManageWorkspaceSettings), not workspace-wide ViewWorkspace. With <see cref="Deleted"/> the query lists the
/// rules deleted within the restore window (UC-AUT-A07), newest first, instead of the live ones.
/// </summary>
public record GetWorkspaceAutomationsQuery(Guid WorkspaceId, Guid? BoardId = null, bool Deleted = false)
    : IQuery<Result<IReadOnlyList<AutomationRuleDto>>>, IAuthenticatedRequest, IReadRequest, IWorkspaceRequest, IRequirePermission
{
    // AU-6: with a board the caller is a board Manager (or workspace Owner/Admin) and sees that board's rules.
    public PermissionAction Action => BoardId is null ? PermissionAction.ManageAutomation : PermissionAction.ManageBoard;
    public ResourceRef Resource => BoardId is { } board
        ? ResourceRef.Create(ResourceKind.Create("work-management.board"), board, WorkspaceId)
        : ResourceRef.Create(ResourceKind.Create("automation.rule"), WorkspaceId, WorkspaceId);
}

public class GetWorkspaceAutomationsQueryHandler : IRequestHandler<GetWorkspaceAutomationsQuery, Result<IReadOnlyList<AutomationRuleDto>>>
{
    private readonly IAutomationDbContext _context;
    private readonly IDateTimeProvider _clock;

    public GetWorkspaceAutomationsQueryHandler(
        IAutomationDbContext context,
        IDateTimeProvider clock)
    {
        _context = context;
        _clock = clock;
    }

    public async Task<Result<IReadOnlyList<AutomationRuleDto>>> Handle(GetWorkspaceAutomationsQuery request, CancellationToken cancellationToken)
    {
        // Live rules are bounded by AutomationRuleLimits; deleted ones are bounded by the restore window and a take.
        var query = _context.AutomationRules
            .AsNoTracking()
            .Where(item => item.WorkspaceId == request.WorkspaceId
                && (request.BoardId == null || item.BoardId == request.BoardId));
        List<AutomationRule> automations;
        if (request.Deleted)
        {
            var since = _clock.UtcNow - GetAutomationExecutionsQueryHandler.DeletedRuleRetention;
            automations = await query
                .Where(item => item.Status == AutomationRuleStatus.Archived && item.UpdatedAt >= since)
                .OrderByDescending(item => item.UpdatedAt)
                .Take(AutomationRuleLimits.MaxRulesPerWorkspace)
                .ToListAsync(cancellationToken);
        }
        else
        {
            automations = await query
                .Where(item => item.Status != AutomationRuleStatus.Archived)
                .OrderBy(item => item.Name)
                .Take(AutomationRuleLimits.MaxRulesPerWorkspace)
                .ToListAsync(cancellationToken);
        }

        var dtos = automations.Select(item => new AutomationRuleDto(
                item.Id,
                item.WorkspaceId,
                item.Name,
                item.Configuration.Trigger.Type,
                item.Configuration.Action.Type,
                JsonSerializer.Serialize(item.Configuration),
                item.IsEnabled,
                item.CreatedAt.UtcDateTime,
                item.UpdatedAt.HasValue ? item.UpdatedAt.Value.UtcDateTime : null,
                item.ExecutorUserId,
                item.DisabledReason,
                item.BoardId,
                item.Configuration.Trigger.Configuration,
                item.ConfigurationVersion,
                item.Configuration.Actions
                    .Select(action => new AutomationActionDto(action.Type, action.Configuration))
                    .ToList(),
                item.Configuration.Condition?.RawJson,
                request.Deleted ? null : AutomationRuleInvalidity.CodeOf(item)))
            .ToList();

        return Result<IReadOnlyList<AutomationRuleDto>>.Success(dtos);
    }
}

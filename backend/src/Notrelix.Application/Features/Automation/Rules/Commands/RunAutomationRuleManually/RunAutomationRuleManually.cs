using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Automation.Abstractions;
using Notrelix.Application.Features.Automation.DTOs;
using Notrelix.Application.Features.Automation.Events;
using Notrelix.Application.Features.Automation.Ports.WorkManagement;
using Notrelix.Domain.Automation;
using DomainBusinessRuleException = Notrelix.Domain.Common.Exceptions.BusinessRuleException;

namespace Notrelix.Application.Features.Automation.Rules.Commands.RunAutomationRuleManually;

/// <summary>
/// UC-AUT-B06: a person presses Run on an item for a rule whose trigger is Manual. Anyone who can edit the item may
/// press it (the permission is the item's UpdateItem, not rule management); the rule's runner is unchanged and
/// still has to hold what the actions need (the evaluator's fire-time check), while the person is recorded as the
/// execution's trigger actor. The rule must be an active manual rule of the item's board. The idempotency key
/// returns the first result, so a repeated request is one execution.
/// </summary>
[IdempotencyOperation("automation.rules.run-manually.v1")]
public record RunAutomationRuleManuallyCommand(Guid AutomationRuleId, Guid BoardItemId)
    : ICommand<Result<ManualAutomationRunDto>>, IWriteRequest, IAuthenticatedRequest, IResourceScopedRequest, IRequirePermission, IIdempotentRequest
{
    public PermissionAction Action => PermissionAction.UpdateItem;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("work-management.board-item"), BoardItemId);
}

public sealed class RunAutomationRuleManuallyCommandHandler : IRequestHandler<RunAutomationRuleManuallyCommand, Result<ManualAutomationRunDto>>
{
    private readonly IAutomationDbContext _context;
    private readonly ICurrentRequestContext _requestContext;
    private readonly N8nAutomationRuleEvaluator _evaluator;
    private readonly IWorkActionPort _workActions;

    public RunAutomationRuleManuallyCommandHandler(
        IAutomationDbContext context,
        ICurrentRequestContext requestContext,
        N8nAutomationRuleEvaluator evaluator,
        IWorkActionPort workActions)
    {
        _context = context;
        _requestContext = requestContext;
        _evaluator = evaluator;
        _workActions = workActions;
    }

    public async Task<Result<ManualAutomationRunDto>> Handle(RunAutomationRuleManuallyCommand request, CancellationToken cancellationToken)
    {
        var workspaceId = _requestContext.RequireWorkspaceId();
        var rule = await _context.AutomationRules
            .FirstOrDefaultAsync(item => item.Id == request.AutomationRuleId && item.WorkspaceId == workspaceId, cancellationToken);
        if (rule is null || rule.IsRemoved || rule.BoardId is not { } boardId)
            throw new NotFoundException(nameof(AutomationRule), request.AutomationRuleId);

        // The item must be on the rule's board of this workspace; any other pairing looks like a missing rule.
        await _workActions.EnsureItemOnBoardAsync(
            request.BoardItemId, boardId,
            new AutomationPrincipal(rule.AccountId, _requestContext.UserId, workspaceId),
            cancellationToken);

        if (rule.Configuration.Trigger.Type != "Manual")
            throw new DomainBusinessRuleException(AutomationRuleCodes.Automation_Manual_NotManual, "Only a rule with a manual trigger can be run by hand.");
        if (rule.Status != AutomationRuleStatus.Active)
            throw new DomainBusinessRuleException(AutomationRuleCodes.Automation_Manual_RuleNotActive, "Turn the rule on before running it.");

        var execution = await _evaluator.ExecuteManualAsync(
            rule.Id, rule.AccountId, workspaceId, boardId, request.BoardItemId, _requestContext.UserId, cancellationToken);
        if (execution is null)
            throw new DomainBusinessRuleException(AutomationRuleCodes.Automation_Manual_NotStarted, "The rule did not start; try again in a moment.");

        return Result<ManualAutomationRunDto>.Success(new ManualAutomationRunDto(
            execution.Id,
            execution.Status.ToString(),
            execution.Status == AutomationExecutionStatus.Skipped ? execution.Error : null));
    }
}

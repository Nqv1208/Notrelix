using Notrelix.Application.Features.Automation.Abstractions;
using Notrelix.Domain.Automation;
using DomainBusinessRuleException = Notrelix.Domain.Common.Exceptions.BusinessRuleException;

namespace Notrelix.Application.Features.Automation.Rules.Services;

/// <summary>
/// UC-AUT-A03: the rules of one workspace (drafts, enabled and disabled, not deleted) are bounded, so the rule
/// list is one bounded read and needs no paging contract. The plan limit counts only enabled rules (UC-AUT-M04);
/// this ceiling is a platform guard against an unbounded list, well above any plan.
/// </summary>
public static class AutomationRuleLimits
{
    public const int MaxRulesPerWorkspace = 200;

    public static async Task EnsureRoomAsync(
        IAutomationDbContext context, Guid workspaceId, CancellationToken cancellationToken)
    {
        var held = await context.AutomationRules.CountAsync(
            rule => rule.WorkspaceId == workspaceId && rule.Status != AutomationRuleStatus.Archived,
            cancellationToken);
        if (held >= MaxRulesPerWorkspace)
            throw new DomainBusinessRuleException(
                AutomationRuleCodes.Automation_Rule_TooManyRules,
                $"The workspace is at its limit of {MaxRulesPerWorkspace} automation rules. Delete a rule you no longer need.");
    }
}

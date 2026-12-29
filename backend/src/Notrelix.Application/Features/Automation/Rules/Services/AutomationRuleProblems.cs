using Notrelix.Application.Features.Automation.DTOs;
using DomainBusinessRuleException = Notrelix.Domain.Common.Exceptions.BusinessRuleException;

namespace Notrelix.Application.Features.Automation.Rules.Services;

/// <summary>
/// What would stop a rule from running now: an invalid definition, no runner, a runner who lost the permission, an archived or
/// deleted target. Read-only. The check before turning a rule on (UC-AUT-E07) and the test run (UC-AUT-G06) share it.
/// </summary>
public static class AutomationRuleProblems
{
    public static async Task<List<AutomationRuleCheckItemDto>> FindAsync(
        AutomationRule rule, AutomationExecutorAuthority authority, CancellationToken cancellationToken)
    {
        var items = new List<AutomationRuleCheckItemDto>();

        if (AutomationRuleInvalidity.CodeOf(rule) is { } invalid)
            items.Add(new AutomationRuleCheckItemDto("invalid-configuration", AutomationRuleCheckItemDto.Blocking, Detail: invalid));

        if (!rule.HasExecutor)
        {
            items.Add(new AutomationRuleCheckItemDto("no-runner", AutomationRuleCheckItemDto.Blocking));
        }
        else
        {
            try
            {
                var broken = await authority.FindBrokenReferencesAsync(
                    rule.AccountId,
                    rule.WorkspaceId,
                    rule.ExecutorUserId!.Value,
                    rule.Configuration,
                    rule.BoardId,
                    rule.Configuration.Trigger.Configuration,
                    cancellationToken);
                items.AddRange(broken.Select(reference => new AutomationRuleCheckItemDto(
                    "broken-reference", AutomationRuleCheckItemDto.Blocking, reference.Kind, reference.Id, reference.Field)));
            }
            catch (ForbiddenException)
            {
                // The runner no longer holds what an action needs: the enable would refuse the same way.
                items.Add(new AutomationRuleCheckItemDto("runner-lost-access", AutomationRuleCheckItemDto.Blocking));
            }
            catch (DomainBusinessRuleException ex)
            {
                // A definition the authority cannot read (for example a malformed action) is the rule's own fault.
                if (items.All(item => item.Code != "invalid-configuration"))
                    items.Add(new AutomationRuleCheckItemDto("invalid-configuration", AutomationRuleCheckItemDto.Blocking, Detail: ex.RuleCode));
            }
        }

        return items;
    }
}

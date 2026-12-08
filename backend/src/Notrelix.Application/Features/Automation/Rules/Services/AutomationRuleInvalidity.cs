using Notrelix.Domain.Automation.RulesEngine;
using DomainBusinessRuleException = Notrelix.Domain.Common.Exceptions.BusinessRuleException;

namespace Notrelix.Application.Features.Automation.Rules.Services;

/// <summary>
/// UC-AUT-B07: a stored rule whose trigger or action the code no longer knows (or whose configuration no longer
/// validates) never runs and cannot be turned on; this names why, so the list and the check can say it.
/// </summary>
public static class AutomationRuleInvalidity
{
    /// <summary>The message of the first reason the rule is invalid, or null when it validates.</summary>
    public static string? ReasonOf(AutomationRule rule)
    {
        try
        {
            AutomationRuleValidator.ValidateForActivation(rule.Name, rule.Configuration);
            return null;
        }
        catch (DomainBusinessRuleException ex)
        {
            return ex.Message;
        }
    }

    /// <summary>The stable rule code of the first reason the rule is invalid, or null when it validates.</summary>
    public static string? CodeOf(AutomationRule rule)
    {
        try
        {
            AutomationRuleValidator.ValidateForActivation(rule.Name, rule.Configuration);
            return null;
        }
        catch (DomainBusinessRuleException ex)
        {
            return ex.RuleCode;
        }
    }
}

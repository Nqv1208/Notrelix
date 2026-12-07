using Notrelix.Application.Features.Automation.Executions.Services;
using DomainBusinessRuleException = Notrelix.Domain.Common.Exceptions.BusinessRuleException;

namespace Notrelix.Application.Features.Automation.Rules.Services;

/// <summary>
/// The checks a manual enable runs before a rule may run: the rule validates, it has a runner, and every target it
/// names is still reachable by that runner. A rule that fails one of them is never resumed or fired by the
/// automation that stopped it, and the reason returned here is the one a person sees on the rule.
/// </summary>
public sealed class AutomationRuleStanding
{
    /// <summary>The runner lost the permission its actions need after the rule was switched on.</summary>
    public const string RunnerNoLongerPermittedReason = "The rule's executor no longer has permission for its actions.";

    private readonly AutomationExecutorAuthority _authority;

    public AutomationRuleStanding(AutomationExecutorAuthority authority)
    {
        _authority = authority;
    }

    /// <returns>The reason the rule must stay stopped, or null when it may run.</returns>
    public async Task<string?> FindStopReasonAsync(AutomationRule rule, CancellationToken cancellationToken)
    {
        if (AutomationRuleInvalidity.ReasonOf(rule) is { } invalid) return invalid;
        if (!rule.HasExecutor) return AutomationMoveItemUseCase.NoExecutorReason;

        try
        {
            var broken = await _authority.FindBrokenReferencesAsync(
                rule.AccountId,
                rule.WorkspaceId,
                rule.ExecutorUserId!.Value,
                rule.Configuration,
                rule.BoardId,
                rule.Configuration.Trigger.Configuration,
                cancellationToken);

            return broken.Count == 0
                ? null
                : $"The rule cannot be enabled: {broken.Count} target(s) it names are archived or deleted.";
        }
        catch (ForbiddenException)
        {
            return RunnerNoLongerPermittedReason;
        }
        catch (DomainBusinessRuleException ex)
        {
            return ex.Message;
        }
    }
}

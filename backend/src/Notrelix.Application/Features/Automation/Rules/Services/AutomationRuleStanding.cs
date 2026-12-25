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

    /// <summary>The rule's board can no longer be reached by its runner (removed, or not visible to the runner).</summary>
    public const string BoardNoLongerReachableReason = "The rule's board can no longer be reached by its executor.";

    /// <summary>This number of the items, groups or boards the rule names are gone.</summary>
    internal static string TargetsGoneReason(string targets) => $"The rule cannot be enabled: {targets} target(s) it names are archived or deleted.";

    private readonly AutomationExecutorAuthority _authority;
    private readonly AutomationRunnerAccess _runnerAccess;

    public AutomationRuleStanding(AutomationExecutorAuthority authority, AutomationRunnerAccess runnerAccess)
    {
        _authority = authority;
        _runnerAccess = runnerAccess;
    }

    /// <returns>The reason the rule must stay stopped, or null when it may run.</returns>
    public async Task<string?> FindStopReasonAsync(AutomationRule rule, CancellationToken cancellationToken)
    {
        if (AutomationRuleInvalidity.ReasonOf(rule) is { } invalid) return invalid;
        if (!rule.HasExecutor) return AutomationMoveItemUseCase.NoExecutorReason;
        if (await FindRunnerPermissionStopAsync(rule, cancellationToken) is { } lostPermission) return lostPermission;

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
                : TargetsGoneReason($"{broken.Count}");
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

    /// <summary>
    /// The shared fire-time check (AUT-020, UC-AUT-B05): the runner must still hold what the enable path asks for.
    /// A workspace rule needs ManageAutomation and ManageIntegrations on its workspace; a board rule needs the runner to
    /// still edit its board (the same proof the enable path runs). Returns the reason the rule must be stopped, or null.
    /// Used by the event evaluator before any execution is created and by the scheduled sweep before it fires.
    /// </summary>
    public async Task<string?> FindRunnerPermissionStopAsync(AutomationRule rule, CancellationToken cancellationToken)
    {
        if (!rule.HasExecutor) return null;
        var runner = rule.ExecutorUserId!.Value;

        if (rule.BoardId is null)
        {
            // The same permission engine the pipeline uses, read for the runner on the rule: custom-role grants count.
            foreach (var action in new[] { "ManageAutomation", "ManageIntegrations" })
            {
                if (!await _runnerAccess.HoldsRuleActionAsync(rule.AccountId, rule.WorkspaceId, rule.Id, runner, action, cancellationToken))
                    return RunnerNoLongerPermittedReason;
            }

            return null;
        }

        try
        {
            await _authority.EnsureBoardEditableAsync(rule.AccountId, rule.WorkspaceId, runner, rule.BoardId.Value, cancellationToken);
            return null;
        }
        catch (ForbiddenException)
        {
            return RunnerNoLongerPermittedReason;
        }
        catch (NotFoundException)
        {
            // Fail closed: a board the runner cannot locate means the rule must not fire on it.
            return BoardNoLongerReachableReason;
        }
    }
}

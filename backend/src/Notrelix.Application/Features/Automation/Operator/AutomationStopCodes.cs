using Notrelix.Application.Features.Automation.Events;
using Notrelix.Application.Features.Automation.Executions.Services;
using Notrelix.Application.Features.Automation.Rules.Services;

namespace Notrelix.Application.Features.Automation.Operator;

/// <summary>
/// The code of each reason the platform stops a rule for. A rule stores the sentence its owner reads; an operator counts
/// codes, so no sentence of a tenant's rule reaches the console. A reason without an entry counts as <see cref="Other"/>.
/// </summary>
public static class AutomationStopCodes
{
    public const string RunnerGone = "runner_gone";
    public const string RunnerNotPermitted = "runner_not_permitted";
    public const string TargetGone = "target_gone";
    public const string BoardArchived = "board_archived";
    public const string RepeatedFailures = "repeated_failures";
    public const string Other = "other";

    /// <summary>The stored sentences as SQL <c>LIKE</c> patterns; a sentence with a number in it has a wildcard there.</summary>
    public static readonly IReadOnlyList<(string Pattern, string Code)> Patterns =
    [
        (AutomationMoveItemUseCase.NoExecutorReason, RunnerGone),
        (AutomationExecutorLifecycle.RemovedReason, RunnerGone),
        (AutomationExecutorLifecycle.SuspendedReason, RunnerGone),
        (AutomationExecutorLifecycle.DemotedReason, RunnerNotPermitted),
        (AutomationMoveItemUseCase.ExecutorForbiddenReason, RunnerNotPermitted),
        (AutomationRuleStanding.RunnerNoLongerPermittedReason, RunnerNotPermitted),
        (AutomationRuleStanding.BoardNoLongerReachableReason, RunnerNotPermitted),
        (AutomationMoveItemUseCase.ExecutorNotFoundReason, TargetGone),
        (AutomationRuleStanding.TargetsGoneReason("%"), TargetGone),
        (AutomationRule.BoardArchivedReason, BoardArchived),
        (N8nAutomationRuleEvaluator.RepeatedFailuresReason("%"), RepeatedFailures),
    ];
}

namespace Notrelix.Domain.Automation.Executions;

/// <summary>
/// The stable codes stored in the error of a Skipped execution that was not skipped by its conditions
/// (a condition not met keeps no code). The history words them; the codes never change.
/// </summary>
public static class AutomationSkipReasons
{
    /// <summary>The conditions could not be read: the item is gone, closed to the runner, or the rule has no item to read.</summary>
    public const string ConditionsUnevaluable = "automation.conditions-unevaluable";

    /// <summary>A chain of rules reached its depth limit, or the fact was caused by the rule's own run.</summary>
    public const string ChainStopped = "automation.chain-stopped";

    /// <summary>UC-AUT-N06: the workspace's pause-all switch was on when the fact arrived, so the rule did not start.</summary>
    public const string WorkspacePaused = "automation.workspace-paused";

    /// <summary>The rule already started its allowance of runs in the window.</summary>
    public const string RateLimited = "automation.rate-limited";

    /// <summary>
    /// UC-AUT-B05: a board schedule's occurrence matched more items than it runs in one pass; the rest are not run and
    /// this record says so once for the occurrence.
    /// </summary>
    public const string ItemCapReached = "item cap reached";
}

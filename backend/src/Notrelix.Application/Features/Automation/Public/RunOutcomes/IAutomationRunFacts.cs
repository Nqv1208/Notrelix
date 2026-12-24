namespace Notrelix.Application.Features.Automation.Public.RunOutcomes;

/// <summary>
/// Run counts of a Workspace's automation over a window, by outcome and by the stable failure class. A run counts once it
/// finished: <see cref="Succeeded"/>, <see cref="Failed"/> or <see cref="Cancelled"/>. A skipped execution (conditions not met) is
/// not a run, and one still queued or running is not counted yet. No payload, error text, response or secret is carried.
/// </summary>
public sealed record AutomationRunOutcomeFact(
    int Succeeded, int Failed, int Cancelled, IReadOnlyList<AutomationFailureCategoryFact> FailuresByClass);

/// <summary>Failed runs of one stable failure class (<c>Unclassified</c> for a run that failed before classes were recorded).</summary>
public sealed record AutomationFailureCategoryFact(string Category, int Runs);

/// <summary>
/// Automation-published fact for Analytics: how many runs of the Workspace (or of one rule) finished in a window, and why the failed
/// ones failed. Analytics asks the question; it never reads Automation persistence. Automation stays the owner of the run truth and
/// nothing here retries or changes a run.
/// </summary>
public interface IAutomationRunFacts
{
    /// <param name="since">Runs that started at or after this instant count.</param>
    /// <param name="ruleId">When set, only the runs of this rule.</param>
    Task<AutomationRunOutcomeFact> OutcomesAsync(
        Guid workspaceId, DateTimeOffset since, Guid? ruleId, CancellationToken cancellationToken);
}

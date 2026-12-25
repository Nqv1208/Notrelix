namespace Notrelix.Application.Features.Automation.Operator;

/// <summary>How many of one kind, by a stable code that this product defines and never by a text that came from a tenant.</summary>
public sealed record AutomationCountDto(string Code, int Count);

/// <summary>The Automation runs and rules of every workspace, counted. Codes, counts and ages only.</summary>
/// <param name="State">A <see cref="AutomationBacklogState"/> by name.</param>
/// <param name="Queued">Runs that wait to start, or wait for another attempt.</param>
/// <param name="QueuedSeconds">How long the oldest of them has waited; 0 when there is none.</param>
/// <param name="Running">Runs that have started and have no outcome yet.</param>
/// <param name="RunningSeconds">How long ago the oldest of them started; 0 when there is none.</param>
/// <param name="Succeeded">Runs that finished well within <see cref="AutomationBacklogPolicy.OutcomeWindow"/>.</param>
/// <param name="Failed">Runs that failed within the same window.</param>
/// <param name="Failures">The failed runs by failure class; <c>unclassified</c> for a run stored before classes existed.</param>
/// <param name="StoppedRules">The rules the platform has switched off and nobody has switched on again, by <see cref="AutomationStopCodes"/>.</param>
public sealed record AutomationHealthDto(
    string State,
    int Queued,
    long QueuedSeconds,
    int Running,
    long RunningSeconds,
    int Succeeded,
    int Failed,
    IReadOnlyList<AutomationCountDto> Failures,
    IReadOnlyList<AutomationCountDto> StoppedRules);

/// <summary>
/// The health of Automation as the platform operator reads it (UC-AUT-N01). It never holds a workspace, a rule, a person,
/// a payload or an error text.
/// </summary>
public interface IOperatorAutomationHealth
{
    Task<AutomationHealthDto> GetAsync(CancellationToken cancellationToken);
}

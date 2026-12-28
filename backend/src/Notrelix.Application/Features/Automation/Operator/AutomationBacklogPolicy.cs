namespace Notrelix.Application.Features.Automation.Operator;

/// <summary>Whether Automation keeps up with the facts that start its runs.</summary>
public enum AutomationBacklogState
{
    Current,
    Lagging,
    Stalled,
}

/// <summary>
/// When the Automation queue counts as behind. The operator console shows this state and the worker's <c>automation</c>
/// health check raises the alert on it, so both always say the same. It looks at how long a run waits and not at how many
/// wait: a queue that grows faster than it is worked off gets older, and a short burst does not.
/// </summary>
public static class AutomationBacklogPolicy
{
    /// <summary>
    /// Longer than a run takes with all its broker retries, which is about four and a half minutes: 4 tries of at most
    /// 15 seconds, repeated 4 times by the bus, and the waits between them. A test computes it from the retry settings.
    /// </summary>
    public static readonly TimeSpan LaggingAfter = TimeSpan.FromMinutes(5);

    public static readonly TimeSpan StalledAfter = TimeSpan.FromHours(1);

    /// <summary>The time the counts of finished runs look back.</summary>
    public static readonly TimeSpan OutcomeWindow = TimeSpan.FromHours(24);

    public static AutomationBacklogState StateOf(TimeSpan oldest) =>
        oldest >= StalledAfter ? AutomationBacklogState.Stalled
        : oldest >= LaggingAfter ? AutomationBacklogState.Lagging
        : AutomationBacklogState.Current;

    /// <summary>The age of a run that is not finished; 0 when there is none, or when another host's clock is ahead.</summary>
    public static TimeSpan AgeOf(DateTimeOffset? since, DateTimeOffset now) =>
        since is { } at && at < now ? now - at : TimeSpan.Zero;
}

namespace Notrelix.Application.Features.WorkManagement.Public.CalendarSource;

/// <summary>
/// Work Management-published facts about one Item that a calendar push needs: where it lives, what it is called and when it is
/// due. Integrations writes them to a provider calendar; it never reads Work persistence.
/// </summary>
public interface IWorkItemCalendarFacts
{
    /// <summary>The Item's facts, or null when it does not exist (or is deleted) in the Workspace.</summary>
    Task<WorkItemCalendarFacts?> FindAsync(Guid workspaceId, Guid itemId, CancellationToken cancellationToken);
}

/// <param name="DueAt">The Item's due moment, or null when it has none.</param>
/// <param name="IsArchived">The Item is archived: it stays readable and is not written to a calendar.</param>
public sealed record WorkItemCalendarFacts(Guid BoardId, string Title, DateTimeOffset? DueAt, bool IsArchived);

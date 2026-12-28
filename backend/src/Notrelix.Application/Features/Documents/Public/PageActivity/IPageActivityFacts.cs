namespace Notrelix.Application.Features.Documents.Public.PageActivity;

/// <param name="WeekStart">The first instant of the week: <c>since</c> plus a whole number of seven-day weeks.</param>
/// <param name="Created">Pages created in the week.</param>
/// <param name="Edited">Pages whose content history got an entry in the week, each page once however often it was edited.</param>
public sealed record PageActivityWeekFact(DateTimeOffset WeekStart, int Created, int Edited);

/// <summary>
/// Documents-published fact for Analytics: how many Pages were created and edited in each week of a window. The caller passes
/// the Page ids it already filtered with the Governance collection visibility (GOV-029); this port never decides who may read a
/// Page and never widens the set, so activity on a Page outside it cannot be seen in the counts. No title or content is carried.
/// </summary>
/// <remarks>
/// Documents keeps no row per save. What it keeps is the page history: an entry is added while a page is being edited (at most
/// every ten minutes), five minutes after the last save when the content differs, on a restore, and when a person names a version.
/// So an edit counts in the week its history entry was added. A live co-edited page writes no history entry yet, so its edits are
/// not counted.
/// </remarks>
public interface IPageActivityFacts
{
    /// <param name="pageIds">Readable Pages the counts cover (an empty set has no activity).</param>
    /// <param name="since">The start of the first week.</param>
    /// <param name="until">The end of the window, normally now.</param>
    /// <returns>The weeks that had activity, in no particular order; a week without any is left out.</returns>
    Task<IReadOnlyList<PageActivityWeekFact>> PerWeekAsync(
        Guid workspaceId,
        IReadOnlyCollection<Guid> pageIds,
        DateTimeOffset since,
        DateTimeOffset until,
        CancellationToken cancellationToken);
}

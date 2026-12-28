namespace Notrelix.Application.Features.Collaboration.Public.CommentActivity;

/// <param name="WeekStart">The first instant of the week: <c>since</c> plus a whole number of seven-day weeks.</param>
/// <param name="Comments">Comments and replies written in the week that are not deleted.</param>
/// <param name="Mentions">Times a person was mentioned in the week, in a comment or in a page; a mentioned team counts once per member told.</param>
public sealed record CommentActivityWeekFact(DateTimeOffset WeekStart, int Comments, int Mentions);

/// <summary>
/// Collaboration-published fact for Analytics: how many comments and mentions each week of a window had. The caller passes the
/// Page ids and Board ids it already filtered with the Governance collection visibility; as in
/// <see cref="CommentSearch.ICommentSearchFacts"/>, a comment or mention counts only when it is on a live, active Page in that
/// set or on a live, active Item of a Board in that set. Counts only: no text, author, mentioned person or target is carried.
/// </summary>
/// <remarks>
/// Chat is a context of its own, so its messages and mentions are not counted here. A mention stays counted when the comment that
/// made it is deleted later: the mention does not record which comment it came from.
/// </remarks>
public interface ICommentActivityFacts
{
    /// <param name="since">The start of the first week.</param>
    /// <param name="until">The end of the window, normally now.</param>
    /// <returns>The weeks that had activity, in no particular order; a week without any is left out.</returns>
    Task<IReadOnlyList<CommentActivityWeekFact>> PerWeekAsync(
        Guid workspaceId,
        IReadOnlyCollection<Guid> readablePageIds,
        IReadOnlyCollection<Guid> readableBoardIds,
        DateTimeOffset since,
        DateTimeOffset until,
        CancellationToken cancellationToken);
}

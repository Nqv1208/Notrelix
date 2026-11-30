namespace Notrelix.Application.Features.Documents.Public.PageSearch;

/// <summary>
/// Documents-published search over Pages for the Workspaces command search (ADR-010). The caller passes the Page
/// ids it already filtered with the Governance collection visibility; this port never decides who may read a Page
/// and never widens the set. Only active Pages (not archived, not deleted) are searched, by title, mark- and
/// case-insensitively. A Page's ancestor path names only ancestors that are in the readable set, so a title the
/// caller cannot read is never disclosed through it. Pages whose title matches come first; then, while there is
/// room, Pages whose text matches, each with an excerpt of its first matching block (UC-DCT-G07).
/// </summary>
public interface IPageSearchFacts
{
    Task<IReadOnlyList<PageSearchHit>> SearchAsync(
        Guid workspaceId,
        IReadOnlyCollection<Guid> readablePageIds,
        string text,
        int limit,
        CancellationToken cancellationToken);
}

/// <param name="SpaceId">The Space the Page is placed in; the caller decides whether it may be disclosed.</param>
/// <param name="Ancestors">Titles of the readable ancestors, outermost first, at most six, stopping at the first unreadable one.</param>
/// <param name="EditorUserId">Who made the last change (the creator when never edited).</param>
/// <param name="BodySnippet">Null when the title matched; otherwise an excerpt of the first matching block from the match on, "…" at a cut end.</param>
public sealed record PageSearchHit(
    Guid Id,
    string Title,
    Guid? SpaceId,
    IReadOnlyList<string> Ancestors,
    DateTimeOffset UpdatedAt,
    Guid? EditorUserId,
    string? BodySnippet = null);

namespace Notrelix.Application.Features.Collaboration.Public.CommentSearch;

/// <summary>
/// Collaboration-published search over comments for the Workspaces command search (UC-COL-G16, Lead decision L20).
/// The caller passes the Page ids and Board ids it already filtered with the Governance collection visibility; a
/// comment is returned only when its target is a live, active Page in that set or a live, active Item of a Board in
/// that set, so a comment on something the caller cannot open is never returned. Deleted comments are left out;
/// replies and resolved comments are searched. Matching is <see cref="Notrelix.Application.Common.Search.SearchTextFolding"/>
/// over the comment text; newest first.
/// </summary>
public interface ICommentSearchFacts
{
    Task<IReadOnlyList<CommentSearchHit>> SearchAsync(
        Guid workspaceId,
        IReadOnlyCollection<Guid> readablePageIds,
        IReadOnlyCollection<Guid> readableBoardIds,
        string text,
        int limit,
        CancellationToken cancellationToken);
}

/// <param name="TargetKind"><c>item</c> or <c>page</c>.</param>
/// <param name="TargetKey">The Item key (<c>KT-91</c>); null for a Page or an Item without one.</param>
/// <param name="TargetTitle">The Item name or the Page title.</param>
/// <param name="BoardId">The Item's Board; null for a Page.</param>
/// <param name="SpaceId">The Space the Page or the Item's Board is placed in; the caller decides whether it may be disclosed.</param>
/// <param name="Excerpt">The comment as plain text, from the match on, "…" at a cut end.</param>
public sealed record CommentSearchHit(
    Guid CommentId,
    Guid? AuthorUserId,
    string Excerpt,
    DateTimeOffset CreatedAt,
    string TargetKind,
    Guid TargetId,
    string? TargetKey,
    string TargetTitle,
    Guid? BoardId,
    Guid? SpaceId);

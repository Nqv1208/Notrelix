using Notrelix.Application.Common.Search;
using Notrelix.Application.Features.Collaboration.Notifications;
using Notrelix.Application.Features.Collaboration.Public.CommentSearch;
using Notrelix.Domain.Documents.Pages;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.CrossContext.Workspaces.Collaboration;

/// <summary>
/// Collaboration-owned implementation of the published comment search consumed by the Workspaces command search
/// (UC-COL-G16). A comment is joined to its target in the same statement and kept only when that target is a live,
/// active Page in the readable Page set or a live, active Item of a Board in the readable Board set; the trigram
/// index on the comment text answers the match.
/// </summary>
public sealed class CommentSearchFactsAdapter : ICommentSearchFacts
{
    private const string PageKind = "documents.page";
    private const string ItemKind = "work-management.board-item";

    private readonly ApplicationDbContext _context;

    public CommentSearchFactsAdapter(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<IReadOnlyList<CommentSearchHit>> SearchAsync(
        Guid workspaceId,
        IReadOnlyCollection<Guid> readablePageIds,
        IReadOnlyCollection<Guid> readableBoardIds,
        string text,
        int limit,
        CancellationToken cancellationToken)
    {
        var pattern = SearchTextFolding.ToPattern(text);
        if (pattern.Length == 0 || limit <= 0 || (readablePageIds.Count == 0 && readableBoardIds.Count == 0))
            return [];

        var pageKind = ResourceKind.Create(PageKind);
        var itemKind = ResourceKind.Create(ItemKind);
        // The comment text is stored as a jsonb string, so the match reads its text (content #>> '{}'), the same
        // expression the trigram index ix_comments_content_trgm is built on. The pattern is a parameter.
        var matchingIds = _context.Database.SqlQuery<Guid>(
            $"SELECT id AS \"Value\" FROM collab.comments WHERE workspace_id = {workspaceId} AND deleted_at IS NULL AND (content #>> '{{}}') ~ {pattern}");
        var matching = _context.Comments
            .AsNoTracking()
            .Where(c => c.WorkspaceId == workspaceId && c.DeletedAt == null && matchingIds.Contains(c.Id));

        var rows = new List<Row>();
        if (readablePageIds.Count > 0)
        {
            rows.AddRange(await (
                    from c in matching
                    where c.Target.Kind == pageKind
                    join p in _context.Pages on c.Target.ResourceId equals p.Id
                    where p.WorkspaceId == workspaceId
                        && p.DeletedAt == null
                        && p.Status != PageStatus.Archived
                        && readablePageIds.Contains(p.Id)
                    orderby c.CreatedAt descending, c.Id
                    select new Row(c.Id, c.CreatedBy, c.Content, c.CreatedAt, "page", p.Id, null, p.Title, null, p.SpaceId))
                .Take(limit)
                .ToListAsync(cancellationToken));
        }

        if (readableBoardIds.Count > 0)
        {
            rows.AddRange(await (
                    from c in matching
                    where c.Target.Kind == itemKind
                    join i in _context.BoardItems on c.Target.ResourceId equals i.Id
                    join b in _context.Boards on i.BoardId equals b.Id
                    where i.WorkspaceId == workspaceId
                        && i.DeletedAt == null
                        && !i.IsArchived
                        && readableBoardIds.Contains(i.BoardId)
                    orderby c.CreatedAt descending, c.Id
                    select new Row(c.Id, c.CreatedBy, c.Content, c.CreatedAt, "item", i.Id, i.ItemKey, i.Name, (Guid?)i.BoardId, b.SpaceId))
                .Take(limit)
                .ToListAsync(cancellationToken));
        }

        return rows
            .OrderByDescending(r => r.CreatedAt)
            .ThenBy(r => r.CommentId)
            .Take(limit)
            .Select(r => new CommentSearchHit(
                r.CommentId,
                r.AuthorUserId,
                SearchExcerpt.Around(NotificationExcerpt.Plain(r.Content), text),
                r.CreatedAt,
                r.TargetKind,
                r.TargetId,
                r.TargetKey,
                r.TargetTitle,
                r.BoardId,
                r.SpaceId))
            .ToList();
    }

    private sealed record Row(
        Guid CommentId,
        Guid? AuthorUserId,
        string Content,
        DateTimeOffset CreatedAt,
        string TargetKind,
        Guid TargetId,
        string? TargetKey,
        string TargetTitle,
        Guid? BoardId,
        Guid? SpaceId);
}

using Notrelix.Application.Features.Collaboration.Public.CommentActivity;
using Notrelix.Infrastructure.CrossContext.Collaboration.Comments;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.CrossContext.Analytics.Collaboration;

/// <summary>
/// Collaboration-owned implementation of the comment activity Analytics reports: one GROUP BY over the window's comments and one
/// over its mentions, each kept only when its target is readable (<see cref="ReadableCommentTargets"/>). No comment is loaded.
/// </summary>
public sealed class CommentActivityFactsAdapter : ICommentActivityFacts
{
    private readonly ApplicationDbContext _context;

    public CommentActivityFactsAdapter(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<IReadOnlyList<CommentActivityWeekFact>> PerWeekAsync(
        Guid workspaceId,
        IReadOnlyCollection<Guid> readablePageIds,
        IReadOnlyCollection<Guid> readableBoardIds,
        DateTimeOffset since,
        DateTimeOffset until,
        CancellationToken cancellationToken)
    {
        if (readablePageIds.Count == 0 && readableBoardIds.Count == 0) return [];

        var pageKind = ReadableCommentTargets.PageKind;
        var itemKind = ReadableCommentTargets.ItemKind;
        var pages = ReadableCommentTargets.Pages(_context, workspaceId, readablePageIds).Select(p => p.Id);
        var items = ReadableCommentTargets.Items(_context, workspaceId, readableBoardIds).Select(i => i.Id);

        var comments = await _context.Comments.AsNoTracking()
            .Where(c => c.WorkspaceId == workspaceId && c.DeletedAt == null && c.CreatedAt >= since && c.CreatedAt <= until
                && ((c.Target.Kind == pageKind && pages.Contains(c.Target.ResourceId))
                    || (c.Target.Kind == itemKind && items.Contains(c.Target.ResourceId))))
            .GroupBy(c => (int)Math.Floor((c.CreatedAt - since).TotalDays / 7d))
            .Select(g => new { Week = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Week, g => g.Count, cancellationToken);

        var mentions = await _context.PageMentions.AsNoTracking()
            .Where(m => m.WorkspaceId == workspaceId && m.CreatedAt >= since && m.CreatedAt <= until
                && ((m.Source.Kind == pageKind && pages.Contains(m.Source.ResourceId))
                    || (m.Source.Kind == itemKind && items.Contains(m.Source.ResourceId))))
            .GroupBy(m => (int)Math.Floor((m.CreatedAt - since).TotalDays / 7d))
            .Select(g => new { Week = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Week, g => g.Count, cancellationToken);

        return comments.Keys.Union(mentions.Keys)
            .Select(week => new CommentActivityWeekFact(
                since.AddDays(7 * week), comments.GetValueOrDefault(week), mentions.GetValueOrDefault(week)))
            .ToList();
    }
}

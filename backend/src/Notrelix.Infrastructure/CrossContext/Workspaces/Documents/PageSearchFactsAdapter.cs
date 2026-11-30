using System.Text.RegularExpressions;
using Notrelix.Application.Common.Search;
using Notrelix.Application.Features.Documents.Abstractions;
using Notrelix.Application.Features.Documents.Public.PageSearch;
using Notrelix.Domain.Documents.Pages;

namespace Notrelix.Infrastructure.CrossContext.Workspaces.Documents;

/// <summary>
/// Documents-owned implementation of the published Page search consumed by the Workspaces command search
/// (ADR-010). Matches Page titles, then Page text (UC-DCT-G07), inside the readable Page ids the caller supplies and one Workspace, in
/// the same statement; an ancestor title enters a Page's location only when that ancestor is readable too.
/// </summary>
public sealed class PageSearchFactsAdapter : IPageSearchFacts
{
    private const int MaxAncestors = 6;

    private readonly IDocumentDbContext _context;

    public PageSearchFactsAdapter(IDocumentDbContext context)
    {
        _context = context;
    }

    public async Task<IReadOnlyList<PageSearchHit>> SearchAsync(
        Guid workspaceId,
        IReadOnlyCollection<Guid> readablePageIds,
        string text,
        int limit,
        CancellationToken cancellationToken)
    {
        var pattern = SearchTextFolding.ToPattern(text);
        if (pattern.Length == 0 || readablePageIds.Count == 0)
            return [];

        var titleHits = await _context.Pages
            .AsNoTracking()
            .Where(p => p.WorkspaceId == workspaceId
                && p.DeletedAt == null
                && p.Status != PageStatus.Archived
                && readablePageIds.Contains(p.Id)
                && Regex.IsMatch(p.Title, pattern))
            .OrderByDescending(p => p.UpdatedAt ?? p.CreatedAt)
            .ThenBy(p => p.Id)
            .Take(limit)
            .Select(p => new Hit(p.Id, p.Title, p.ParentId, p.SpaceId, p.UpdatedBy ?? p.CreatedBy, p.UpdatedAt ?? p.CreatedAt, null))
            .ToListAsync(cancellationToken);
        var hits = titleHits.Concat(await BodyHitsAsync(
            workspaceId, readablePageIds, pattern, text, titleHits.Select(h => h.Id).ToList(), limit - titleHits.Count, cancellationToken)).ToList();
        if (hits.Count == 0)
            return [];

        // Walk up level by level; the walk of a Page ends at its first ancestor that is not readable.
        var known = new Dictionary<Guid, (string Title, Guid? ParentId)>();
        var next = hits.Where(h => h.ParentId.HasValue).Select(h => h.ParentId!.Value).ToHashSet();
        for (var level = 0; level < MaxAncestors && next.Count > 0; level++)
        {
            var wanted = next.Where(id => !known.ContainsKey(id)).ToList();
            if (wanted.Count > 0)
            {
                var rows = await _context.Pages
                    .AsNoTracking()
                    .Where(p => wanted.Contains(p.Id)
                        && p.WorkspaceId == workspaceId
                        && p.DeletedAt == null
                        && readablePageIds.Contains(p.Id))
                    .Select(p => new { p.Id, p.Title, p.ParentId })
                    .ToListAsync(cancellationToken);
                foreach (var row in rows)
                    known[row.Id] = (row.Title, row.ParentId);
            }

            next = wanted.Where(known.ContainsKey).Select(id => known[id].ParentId).OfType<Guid>().ToHashSet();
        }

        return hits.Select(h => new PageSearchHit(
            h.Id,
            h.Title,
            h.SpaceId,
            AncestorsOf(h.ParentId, known),
            h.At,
            h.EditorUserId,
            h.BodySnippet)).ToList();
    }

    /// <summary>
    /// Pages whose text matches and whose title did not (UC-DCT-G07), newest change first, each with an excerpt of
    /// its first matching block. Only live blocks of readable, active Pages are read; the trigram index on
    /// <c>search_text</c> answers the match.
    /// </summary>
    private async Task<IReadOnlyList<Hit>> BodyHitsAsync(
        Guid workspaceId,
        IReadOnlyCollection<Guid> readablePageIds,
        string pattern,
        string text,
        IReadOnlyCollection<Guid> titleHitIds,
        int room,
        CancellationToken cancellationToken)
    {
        if (room <= 0)
            return [];

        var matchingPageIds = _context.Blocks
            .Where(b => b.WorkspaceId == workspaceId
                && b.DeletedAt == null
                && readablePageIds.Contains(b.PageId)
                && !titleHitIds.Contains(b.PageId)
                && Regex.IsMatch(b.SearchText, pattern))
            .Select(b => b.PageId);
        var pages = await _context.Pages
            .AsNoTracking()
            .Where(p => p.WorkspaceId == workspaceId
                && p.DeletedAt == null
                && p.Status != PageStatus.Archived
                && matchingPageIds.Contains(p.Id))
            .OrderByDescending(p => p.UpdatedAt ?? p.CreatedAt)
            .ThenBy(p => p.Id)
            .Take(room)
            .Select(p => new { p.Id, p.Title, p.ParentId, p.SpaceId, Editor = p.UpdatedBy ?? p.CreatedBy, At = p.UpdatedAt ?? p.CreatedAt })
            .ToListAsync(cancellationToken);
        if (pages.Count == 0)
            return [];

        var pageIds = pages.Select(p => p.Id).ToList();
        var blocks = await _context.Blocks
            .AsNoTracking()
            .Where(b => pageIds.Contains(b.PageId) && b.DeletedAt == null && Regex.IsMatch(b.SearchText, pattern))
            .GroupBy(b => b.PageId)
            .Select(g => g.OrderBy(b => b.Position).Select(b => new { b.PageId, b.SearchText }).First())
            .ToListAsync(cancellationToken);
        var first = blocks.ToDictionary(b => b.PageId, b => b.SearchText);

        return pages
            .Select(p => new Hit(p.Id, p.Title, p.ParentId, p.SpaceId, p.Editor, p.At,
                first.TryGetValue(p.Id, out var body) ? SearchExcerpt.Around(body, text) : null))
            .ToList();
    }

    private sealed record Hit(Guid Id, string Title, Guid? ParentId, Guid? SpaceId, Guid? EditorUserId, DateTimeOffset At, string? BodySnippet);

    private static IReadOnlyList<string> AncestorsOf(Guid? parentId, IReadOnlyDictionary<Guid, (string Title, Guid? ParentId)> known)
    {
        var path = new List<string>();
        var current = parentId;
        while (current is { } id && path.Count < MaxAncestors && known.TryGetValue(id, out var ancestor))
        {
            path.Insert(0, ancestor.Title);
            current = ancestor.ParentId;
        }

        return path;
    }
}

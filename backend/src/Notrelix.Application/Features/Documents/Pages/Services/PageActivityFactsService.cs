using Notrelix.Application.Features.Documents.Abstractions;
using Notrelix.Application.Features.Documents.Public.PageActivity;

namespace Notrelix.Application.Features.Documents.Pages.Services;

/// <summary>Documents-owned implementation of the page activity Analytics reports: two GROUP BY reads over the given Pages, no row loaded.</summary>
public sealed class PageActivityFactsService : IPageActivityFacts
{
    private readonly IDocumentDbContext _context;

    public PageActivityFactsService(IDocumentDbContext context) => _context = context;

    public async Task<IReadOnlyList<PageActivityWeekFact>> PerWeekAsync(
        Guid workspaceId,
        IReadOnlyCollection<Guid> pageIds,
        DateTimeOffset since,
        DateTimeOffset until,
        CancellationToken cancellationToken)
    {
        if (pageIds.Count == 0) return [];
        var ids = pageIds.ToArray();

        var created = await _context.Pages.AsNoTracking()
            .Where(p => p.WorkspaceId == workspaceId && p.DeletedAt == null && ids.Contains(p.Id)
                && p.CreatedAt >= since && p.CreatedAt <= until)
            .GroupBy(p => (int)Math.Floor((p.CreatedAt - since).TotalDays / 7d))
            .Select(g => new { Week = g.Key, Pages = g.Count() })
            .ToDictionaryAsync(g => g.Week, g => g.Pages, cancellationToken);

        var edited = await _context.DocumentVersions.AsNoTracking()
            .Where(v => v.WorkspaceId == workspaceId && ids.Contains(v.PageId)
                && v.CreatedAt >= since && v.CreatedAt <= until)
            .GroupBy(v => (int)Math.Floor((v.CreatedAt - since).TotalDays / 7d))
            .Select(g => new { Week = g.Key, Pages = g.Select(v => v.PageId).Distinct().Count() })
            .ToDictionaryAsync(g => g.Week, g => g.Pages, cancellationToken);

        return created.Keys.Union(edited.Keys)
            .Select(week => new PageActivityWeekFact(
                since.AddDays(7 * week), created.GetValueOrDefault(week), edited.GetValueOrDefault(week)))
            .ToList();
    }
}

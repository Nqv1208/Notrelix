using Notrelix.Application.Features.Collaboration.Abstractions;
using Notrelix.Application.Features.Collaboration.Public.ResourceSummary;
using Notrelix.Application.Common.Context;
namespace Notrelix.Infrastructure.CrossContext.Collaboration.ResourceSummary;

/// <summary>
/// Collaboration-owned implementation of the published resource summary
/// contract. Reads Collaboration-managed comment/attachment storage and
/// projects aggregated counts per canonical resource; consumers never touch
/// Collaboration tables.
/// </summary>
public sealed class PostgresCollaborationResourceSummary : ICollaborationResourceSummary
{
    private readonly ICollaborationDbContext _context;
    private readonly ICurrentRequestContext _requestContext;

    public PostgresCollaborationResourceSummary(ICollaborationDbContext context, ICurrentRequestContext requestContext)
    {
        _context = context;
        _requestContext = requestContext;
    }

    public async Task<IReadOnlyDictionary<(string Kind, Guid ResourceId), CollaborationResourceSummaryFact>> GetSummariesAsync(
        IReadOnlyCollection<(string Kind, Guid ResourceId)> resources,
        CancellationToken cancellationToken)
    {
        var summaries = new Dictionary<(string Kind, Guid ResourceId), CollaborationResourceSummaryFact>(resources.Count);
        if (resources.Count == 0)
        {
            return summaries;
        }

        var idsByKind = resources
            .GroupBy(resource => resource.Kind)
            .ToDictionary(group => group.Key, group => group.Select(r => r.ResourceId).Distinct().ToArray());

        foreach (var (kind, ids) in idsByKind)
        {
            var kindValue = ResourceKind.Create(kind);
            var commentCounts = await _context.Comments
                .AsNoTracking()
                .Where(comment => comment.Target.Kind == kindValue
                                  && ids.Contains(comment.Target.ResourceId)
                                  && comment.DeletedAt == null)
                .GroupBy(comment => comment.Target.ResourceId)
                .Select(group => new { ResourceId = group.Key, Count = group.Count() })
                .ToDictionaryAsync(item => item.ResourceId, item => item.Count, cancellationToken);

            var attachmentCounts = await _context.Attachments
                .AsNoTracking()
                .Where(attachment => attachment.Target.Kind == kindValue
                                     && ids.Contains(attachment.Target.ResourceId))
                .GroupBy(attachment => attachment.Target.ResourceId)
                .Select(group => new { ResourceId = group.Key, Count = group.Count() })
                .ToDictionaryAsync(item => item.ResourceId, item => item.Count, cancellationToken);

            var unreadCounts = await UnreadCommentCountsAsync(kind, kindValue, ids, cancellationToken);

            foreach (var id in ids)
            {
                summaries[(kind, id)] = new CollaborationResourceSummaryFact(
                    id,
                    kind,
                    commentCounts.GetValueOrDefault(id),
                    attachmentCounts.GetValueOrDefault(id),
                    unreadCounts.GetValueOrDefault(id));
            }
        }

        return summaries;
    }

    /// <summary>
    /// The calling person's unread comments per resource (UC-COL-G14, L17): live comments by someone else created
    /// after that person's read boundary; without a boundary every such comment is unread. A system or anonymous
    /// caller has no read state, so nothing is unread.
    /// </summary>
    private async Task<Dictionary<Guid, int>> UnreadCommentCountsAsync(
        string kind, ResourceKind kindValue, Guid[] ids, CancellationToken cancellationToken)
    {
        var userId = _requestContext.IsAuthenticated ? _requestContext.UserId : Guid.Empty;
        if (userId == Guid.Empty || _requestContext.IsSystemContext)
        {
            return [];
        }

        var boundaries = _context.ResourceReadStates
            .AsNoTracking()
            .Where(state => state.UserId == userId && state.ResourceKind == kind && ids.Contains(state.ResourceId));

        return await _context.Comments
            .AsNoTracking()
            .Where(comment => comment.Target.Kind == kindValue
                              && ids.Contains(comment.Target.ResourceId)
                              && comment.DeletedAt == null
                              && comment.CreatedBy != userId
                              && !boundaries.Any(state => state.ResourceId == comment.Target.ResourceId
                                                          && state.LastReadAt != null
                                                          && state.LastReadAt >= comment.CreatedAt))
            .GroupBy(comment => comment.Target.ResourceId)
            .Select(group => new { ResourceId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.ResourceId, item => item.Count, cancellationToken);
    }
}
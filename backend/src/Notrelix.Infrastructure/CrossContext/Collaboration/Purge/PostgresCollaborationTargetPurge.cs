using Microsoft.EntityFrameworkCore;
using Notrelix.Application.Features.Collaboration.Public.Purge;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.CrossContext.Collaboration.Purge;

/// <summary>
/// Postgres side of <see cref="ICollaborationTargetPurge"/>. Runs on the caller's context and transaction:
/// reactions of the targets' comments, the mentions made on the targets, the comments, the reactions on the targets themselves,
/// watchers, read states and pending uploads are deleted; live attachments are marked deleted so the attachment
/// reaper removes their stored objects and then the rows.
/// </summary>
public sealed class PostgresCollaborationTargetPurge : ICollaborationTargetPurge
{
    private readonly ApplicationDbContext _context;

    public PostgresCollaborationTargetPurge(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<long> PurgeAsync(
        string resourceKind, IReadOnlyCollection<Guid> resourceIds, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (resourceIds.Count == 0) return 0;
        var ids = resourceIds.Distinct().ToArray();
        var db = _context.Database;
        long rows = 0;

        rows += await db.ExecuteSqlInterpolatedAsync($"""
            DELETE FROM collab.reactions
            WHERE resource_id IN (SELECT id FROM collab.comments WHERE resource_type = {resourceKind} AND resource_id = ANY({ids}))
               OR (resource_type = {resourceKind} AND resource_id = ANY({ids}))
            """, cancellationToken);
        rows += await db.ExecuteSqlInterpolatedAsync($"""
            DELETE FROM collab.mentions WHERE source_type = {resourceKind} AND source_id = ANY({ids})
            """, cancellationToken);
        // Replies first, then the threads they answer.
        rows += await db.ExecuteSqlInterpolatedAsync($"""
            DELETE FROM collab.comments
            WHERE resource_type = {resourceKind} AND resource_id = ANY({ids}) AND parent_id IS NOT NULL
            """, cancellationToken);
        rows += await db.ExecuteSqlInterpolatedAsync($"""
            DELETE FROM collab.comments WHERE resource_type = {resourceKind} AND resource_id = ANY({ids})
            """, cancellationToken);
        rows += await db.ExecuteSqlInterpolatedAsync($"""
            DELETE FROM collab.resource_watchers WHERE target_type = {resourceKind} AND target_id = ANY({ids})
            """, cancellationToken);
        rows += await db.ExecuteSqlInterpolatedAsync($"""
            DELETE FROM collab.resource_read_states WHERE resource_type = {resourceKind} AND resource_id = ANY({ids})
            """, cancellationToken);
        rows += await db.ExecuteSqlInterpolatedAsync($"""
            DELETE FROM collab.attachment_pending_uploads WHERE resource_type = {resourceKind} AND resource_id = ANY({ids})
            """, cancellationToken);
        rows += await db.ExecuteSqlInterpolatedAsync($"""
            UPDATE collab.attachments SET deleted_at = {now}
            WHERE resource_type = {resourceKind} AND resource_id = ANY({ids}) AND deleted_at IS NULL
            """, cancellationToken);
        return rows;
    }
}

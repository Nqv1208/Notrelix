using Notrelix.Application.Common.Models;

namespace Notrelix.Application.Features.Collaboration.Comments.Ports;

/// <summary>
/// Reads the deleted comments of one target that still have live replies, so the thread can keep them as tombstones.
/// Deleted comments are hidden from every other read, which is why this read exists. The caller has already been
/// authorized to view the target. Oldest first, after the cursor, at most <paramref name="limit"/> rows (all when null).
/// </summary>
public interface ICommentTombstoneReader
{
    Task<IReadOnlyList<Comment>> ListAsync(
        ResourceKind targetKind,
        Guid targetId,
        TimeCursorPosition? after,
        int? limit,
        CancellationToken cancellationToken);

    /// <summary>
    /// The soft-deleted comment with this id, tracked so a restore can be saved, or null when it is live, purged or unknown.
    /// Row-level security still bounds it to the caller's account; the caller checks the target rights.
    /// </summary>
    Task<Comment?> FindDeletedAsync(Guid commentId, CancellationToken cancellationToken);
}

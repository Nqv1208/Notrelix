using Notrelix.Application.Features.Collaboration.Abstractions;
using Notrelix.Application.Features.Collaboration.Public.Watchers;
using Notrelix.Application.Features.Documents.Public.PageViewAccess;
using Notrelix.Application.Common.Exceptions;
using Notrelix.Domain.Collaboration.Watchers;
using Notrelix.Domain.Common.Exceptions;
using Notrelix.Infrastructure.Data.Abstractions;

namespace Notrelix.Infrastructure.Messaging.Consumers.Collaboration;

/// <summary>
/// The comment side of notifications that is not about an Item's followers: who a reply is for (UC-COL-D11, L8),
/// and a Page's followers (UC-COL-B17, UC-COL-D12). Every write is idempotent by the source event and person, and
/// a page notification goes only to people who can open the page when it is delivered (COL-030).
/// </summary>
public class CommentThreadNotifier
{
    public const string PageKind = "documents.page";

    private readonly ICollaborationDbContext _collaboration;
    private readonly INotificationDbContext _notifications;
    private readonly IResourceFollowers _followers;
    private readonly IPageViewAccess _pageAccess;

    public CommentThreadNotifier(
        ICollaborationDbContext collaboration,
        INotificationDbContext notifications,
        IResourceFollowers followers,
        IPageViewAccess pageAccess)
    {
        _collaboration = collaboration;
        _notifications = notifications;
        _followers = followers;
        _pageAccess = pageAccess;
    }

    /// <summary>
    /// The people a reply is for: the author of the comment it answers and of the earlier replies in that thread,
    /// never the replier (L8). Deleted comments do not count.
    /// </summary>
    public async Task<IReadOnlyList<Guid>> ReplyRecipientsAsync(Guid parentCommentId, Guid replyId, Guid replierId, CancellationToken ct)
    {
        var reply = await _collaboration.Comments.AsNoTracking()
            .Where(c => c.Id == replyId)
            .Select(c => new { c.CreatedAt })
            .FirstOrDefaultAsync(ct);
        var before = reply?.CreatedAt ?? DateTimeOffset.MaxValue;

        var authors = await _collaboration.Comments.AsNoTracking()
            .Where(c => c.DeletedAt == null
                        && (c.Id == parentCommentId || (c.ParentId == parentCommentId && c.Id != replyId && c.CreatedAt <= before))
                        && c.CreatedBy != null)
            .Select(c => c.CreatedBy!.Value)
            .Distinct()
            .ToListAsync(ct);
        return authors.Where(id => id != replierId).ToList();
    }

    /// <summary>Makes the person follow the Page unless they already do (a page commenter follows it, UC-COL-B17).</summary>
    public async Task EnsureFollowingPageAsync(
        Guid accountId, Guid workspaceId, Guid pageId, Guid userId, DateTimeOffset now, CancellationToken ct)
    {
        var kind = ResourceKind.Create(PageKind);
        var already = await _collaboration.ResourceWatchers
            .AnyAsync(w => w.UserId == userId && w.Target.Kind == kind && w.Target.ResourceId == pageId, ct);
        if (already) return;

        _collaboration.ResourceWatchers.Add(ResourceWatcher.Create(
            accountId, workspaceId, ResourceRef.Create(kind, pageId, workspaceId), userId, userId, now));
        await _notifications.SaveChangesAsync(ct); // the same unit of work as the collaboration set
    }

    /// <summary>The Page's followers except the actor and <paramref name="alsoExcluded"/>.</summary>
    public async Task<IReadOnlyList<Guid>> PageFollowersAsync(
        Guid pageId, Guid? actorUserId, IReadOnlyCollection<Guid> alsoExcluded, CancellationToken ct) =>
        (await _followers.FollowerIdsAsync(PageKind, pageId, ct))
            .Where(id => id != actorUserId && !alsoExcluded.Contains(id))
            .ToList();

    /// <summary>One notification about the Page to each listed person who can open it now.</summary>
    public async Task NotifyOnPageAsync(
        Guid accountId,
        Guid workspaceId,
        Guid pageId,
        Guid? actorUserId,
        Guid sourceEventId,
        string producedType,
        string title,
        string? body,
        IReadOnlyCollection<Guid> recipients,
        DateTimeOffset now,
        CancellationToken ct)
    {
        var allowed = new List<Guid>();
        foreach (var userId in recipients.Distinct())
        {
            if (await CanViewPageAsync(accountId, workspaceId, pageId, userId, ct)) allowed.Add(userId);
        }

        await NotificationFanOut.WriteAsync(
            _notifications, accountId, workspaceId, PageKind, "Page", pageId, actorUserId, sourceEventId,
            sourceEventId.ToString(), producedType, title, body, allowed, now, ct);
    }

    private async Task<bool> CanViewPageAsync(Guid accountId, Guid workspaceId, Guid pageId, Guid userId, CancellationToken ct)
    {
        try
        {
            return await _pageAccess.CanViewAsync(accountId, workspaceId, pageId, userId, ct);
        }
        catch (Exception ex) when (ex is DomainException or NotFoundException or ForbiddenException)
        {
            return false;
        }
    }
}

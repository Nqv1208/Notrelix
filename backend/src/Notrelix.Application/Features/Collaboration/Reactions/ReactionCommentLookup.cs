using Notrelix.Application.Features.Collaboration.Abstractions;

namespace Notrelix.Application.Features.Collaboration.Reactions;

internal static class ReactionCommentLookup
{
    public const string BoardItemKind = "work-management.board-item";
    public const string CommentKind = "collaboration.comment";
    public const string PageKind = "documents.page";

    /// <summary>The live comment, required to sit on the authorized item so a comment id cannot borrow another item's permission.</summary>
    public static async Task<Comment> RequireOnItemAsync(ICollaborationDbContext context, Guid boardItemId, Guid commentId, CancellationToken ct)
    {
        var itemKind = ResourceKind.Create(BoardItemKind);
        return await context.Comments.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == commentId && c.Target.Kind == itemKind && c.Target.ResourceId == boardItemId && c.DeletedAt == null, ct)
            ?? throw new NotFoundException(nameof(Comment), commentId);
    }

    /// <summary>The live comment, required to sit on the authorized page (UC-COL-A11), for the same reason.</summary>
    public static async Task<Comment> RequireOnPageAsync(ICollaborationDbContext context, Guid pageId, Guid commentId, CancellationToken ct)
    {
        var pageKind = ResourceKind.Create(PageKind);
        return await context.Comments.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == commentId && c.Target.Kind == pageKind && c.Target.ResourceId == pageId && c.DeletedAt == null, ct)
            ?? throw new NotFoundException(nameof(Comment), commentId);
    }

    /// <summary>Adds the person's reaction unless they hold it (UC-COL-A09); concurrent adds serialize on the lock. True when it changed something.</summary>
    public static async Task<bool> AddAsync(
        ICollaborationDbContext context, IReactionWriteLock reactionLock, Guid accountId, Guid workspaceId, Guid userId,
        Comment comment, string code, DateTimeOffset now, CancellationToken ct)
    {
        var target = ResourceRef.Create(ResourceKind.Create(CommentKind), comment.Id, workspaceId);
        var emoji = Emoji.Create(code);
        await reactionLock.AcquireAsync(comment.Id, userId, emoji.Code, ct);

        var exists = await context.Reactions.AsNoTracking()
            .AnyAsync(r => r.Target.Kind == target.Kind && r.Target.ResourceId == comment.Id && r.UserId == userId && r.Emoji.Code == emoji.Code, ct);
        if (exists) return false;

        context.Reactions.Add(Reaction.Create(accountId, workspaceId, target, userId, emoji, now));
        return true;
    }

    /// <summary>Withdraws the person's reaction; one they do not hold removes nothing (false).</summary>
    public static async Task<bool> RemoveAsync(ICollaborationDbContext context, Guid userId, Comment comment, string code, DateTimeOffset now, CancellationToken ct)
    {
        var commentKind = ResourceKind.Create(CommentKind);
        var held = await context.Reactions
            .Where(r => r.Target.Kind == commentKind && r.Target.ResourceId == comment.Id && r.UserId == userId && r.Emoji.Code == code)
            .ToListAsync(ct);
        foreach (var reaction in held)
        {
            reaction.Remove(now);
            context.Reactions.Remove(reaction);
        }
        return held.Count > 0;
    }
}

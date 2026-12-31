using Notrelix.Application.Features.WorkManagement.Abstractions;
using Notrelix.Application.Features.WorkManagement.BoardItems.Commands.CreateBoardItem;
using Notrelix.Application.Features.WorkManagement.BoardItems.Commands.UpdateBoardItem;
using Notrelix.Application.Features.WorkManagement.Ordering;
using Notrelix.Application.Features.WorkManagement.Public.IssueMirror;
using Notrelix.Application.Features.WorkManagement.Public.ItemMovement;

namespace Notrelix.Application.Features.WorkManagement.BoardItems.Services;

public sealed class WorkIssueMirror(
    IWorkManagementDbContext context,
    IWorkItemActionAuthorizer authorizer,
    WorkPlacementResolver placement,
    IBoardItemKeyAllocator keys,
    IDateTimeProvider clock,
    IBoardRealtimeNotifier? realtime = null) : IWorkIssueMirror
{
    public int TitleMaxLength => BoardItem.NameMaxLength;
    public int DescriptionMaxLength => BoardItem.DescriptionMaxLength;

    public Task<bool> MayCreateAsync(MirrorActor actor, Guid boardId, CancellationToken cancellationToken)
        => AllowedAsync(() => authorizer.AuthorizeBoardCommandAsync(
            Identity(actor), boardId, new CreateBoardItemCommand(boardId, Guid.Empty, "issue"), cancellationToken));

    public Task<bool> MayUpdateAsync(MirrorActor actor, Guid itemId, CancellationToken cancellationToken)
        => AllowedAsync(() => authorizer.AuthorizeItemCommandAsync(
            Identity(actor), itemId, new UpdateBoardItemCommand(itemId, null, null, null, 0), cancellationToken));

    public async Task<MirrorItem?> CreateAsync(
        MirrorActor actor, Guid boardId, string title, string? description, bool completed, bool imported,
        CancellationToken cancellationToken)
    {
        if (!await context.Boards.AnyAsync(
                b => b.Id == boardId && b.WorkspaceId == actor.WorkspaceId && b.DeletedAt == null && !b.IsArchived, cancellationToken))
            return null;
        var group = await context.BoardGroups.AsNoTracking()
            .Where(g => g.BoardId == boardId && g.DeletedAt == null && !g.IsArchived)
            .OrderBy(g => g.Position).FirstOrDefaultAsync(cancellationToken);
        if (group is null) return null;

        var position = await placement.ResolveAsync(
            new WorkOrderingScope(WorkOrderingScopeKind.GroupItems, group.Id), WorkPlacementIntent.Append,
            ct => GroupItemSiblings.LoadAsync(context, group.Id, ct), cancellationToken);
        BoardItemKey key;
        try
        {
            key = (await keys.AllocateAsync(context, boardId, 1, cancellationToken))[0];
        }
        catch (ConflictException)
        {
            return null; // the board holds its published number of active items
        }

        var now = clock.UtcNow;
        var item = BoardItem.CreateRoot(
            actor.AccountId, actor.WorkspaceId, boardId, group.Id, title, position, actor.UserId, now,
            itemKey: key.Key, itemSequence: key.Sequence, descriptionMd: description);
        await BoardItemFieldWrites.ApplyCreateRulesAsync(context, item, actor.UserId, now, cancellationToken);
        if (completed) item.CompleteOccurrence(now, actor.UserId, now);
        if (imported) item.AnnounceAsImported();
        context.BoardItems.Add(item);
        await NotifyAsync(actor, boardId, "CreateBoardItem", cancellationToken);
        return View(item);
    }

    public async Task<MirrorItem?> ReadAsync(Guid workspaceId, Guid itemId, CancellationToken cancellationToken)
    {
        var item = await context.BoardItems.AsNoTracking()
            .FirstOrDefaultAsync(i => i.Id == itemId && i.WorkspaceId == workspaceId && i.DeletedAt == null, cancellationToken);
        return item is null ? null : View(item);
    }

    public async Task<MirrorItem?> ApplyAsync(MirrorActor actor, Guid itemId, MirrorItemChange change, CancellationToken cancellationToken)
    {
        var item = await context.BoardItems
            .FirstOrDefaultAsync(i => i.Id == itemId && i.WorkspaceId == actor.WorkspaceId && i.DeletedAt == null, cancellationToken);
        if (item is null) return null;
        if (item.IsArchived) return View(item);

        var now = clock.UtcNow;
        var before = item.Version;
        if (change.Title is { } title) item.Rename(title, actor.UserId, now);
        if (change.SetDescription) item.SetDescription(change.Description, actor.UserId, now);
        if (change.Completed == true) item.CompleteOccurrence(now, actor.UserId, now);
        else if (change.Completed == false) item.Reopen(actor.UserId, now);
        if (item.Version != before) await NotifyAsync(actor, item.BoardId, "UpdateBoardItem", cancellationToken);
        return View(item);
    }

    private static async Task<bool> AllowedAsync(Func<Task> authorize)
    {
        try
        {
            await authorize();
            return true;
        }
        catch (Exception ex) when (ex is ForbiddenException or NotFoundException)
        {
            return false;
        }
    }

    private static WorkItemActionIdentity Identity(MirrorActor actor)
        => new(Guid.CreateVersion7(), actor.AccountId, actor.WorkspaceId, actor.UserId);

    private Task NotifyAsync(MirrorActor actor, Guid boardId, string changeKind, CancellationToken cancellationToken)
        => realtime is null
            ? Task.CompletedTask
            : realtime.NotifyBoardAsync(
                boardId, changeKind, actor.AccountId, actor.WorkspaceId, actor.UserId, null, null, cancellationToken);

    private static MirrorItem View(BoardItem item) => new(
        item.Id, item.BoardId, item.Name, item.DescriptionMd, item.CompletedAt is not null, item.IsArchived, item.Version);
}

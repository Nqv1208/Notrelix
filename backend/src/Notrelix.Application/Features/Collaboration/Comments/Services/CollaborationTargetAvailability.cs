using Notrelix.Application.Features.WorkManagement.Public.ItemNotifications;
using Notrelix.Domain.Collaboration;

namespace Notrelix.Application.Features.Collaboration.Comments.Services;

/// <summary>
/// Whether the item a comment or reaction belongs to is still there (UC-COL-F01). The item routes authorize against the
/// Board, which still answers for an item in the trash (a restore needs that), so a trashed item's comments would stay
/// readable and writable without this check. Work Management's item fact is null once the item is trashed or purged.
/// A restore makes the fact answer again, so the comments return with the item. An archived item stays readable, as its
/// card shows, and takes no new comment or reaction (the item itself takes no change while archived).
/// </summary>
public interface ICollaborationTargetAvailability
{
    /// <param name="forWrite">The caller adds or removes something; an archived item refuses it.</param>
    /// <exception cref="NotFoundException">The target is a board item that no longer exists in the Workspace.</exception>
    /// <exception cref="Notrelix.Domain.Common.Exceptions.BusinessRuleException">A write on an archived board item.</exception>
    Task RequireAsync(ResourceRef target, bool forWrite, CancellationToken cancellationToken);
}

public sealed class CollaborationTargetAvailability(IWorkItemNotificationFacts items, IExecutionContextReader context)
    : ICollaborationTargetAvailability
{
    private const string BoardItemKind = "work-management.board-item";

    public async Task RequireAsync(ResourceRef target, bool forWrite, CancellationToken cancellationToken)
    {
        if (target.Kind.Value != BoardItemKind) return;
        var workspaceId = context.Snapshot?.WorkspaceId ?? context.WorkspaceId ?? Guid.Empty;
        var item = await items.FindAsync(workspaceId, target.ResourceId, null, cancellationToken)
            ?? throw new NotFoundException("BoardItem", target.ResourceId);
        if (forWrite && item.IsArchived)
            throw new Notrelix.Domain.Common.Exceptions.BusinessRuleException(
                CollaborationRuleCodes.Collaboration_Target_Archived, "An archived board item takes no new comment, reaction, attachment or follower.");
    }
}

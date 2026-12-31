namespace Notrelix.Application.Features.WorkManagement.Public.IssueMirror;

/// <summary>The person a mirrored change runs as, inside one workspace.</summary>
public sealed record MirrorActor(Guid AccountId, Guid WorkspaceId, Guid UserId);

public sealed record MirrorItem(Guid Id, Guid BoardId, string Title, string? Description, bool Completed, bool Archived, long Version);

/// <summary>A change to a mirrored item; a null member is left as it is.</summary>
public sealed record MirrorItemChange(string? Title = null, string? Description = null, bool SetDescription = false, bool? Completed = null);

/// <summary>
/// Work Management's side of mirroring an external issue as a board item. Every write is authorized as the actor with the
/// same decision as the HTTP command, goes through the item's own methods and sends no notification or mention.
/// </summary>
public interface IWorkIssueMirror
{
    int TitleMaxLength { get; }
    int DescriptionMaxLength { get; }

    Task<bool> MayCreateAsync(MirrorActor actor, Guid boardId, CancellationToken cancellationToken);

    Task<bool> MayUpdateAsync(MirrorActor actor, Guid itemId, CancellationToken cancellationToken);

    /// <summary>Null when the board takes no new item: gone, archived, without a group or full.</summary>
    Task<MirrorItem?> CreateAsync(
        MirrorActor actor, Guid boardId, string title, string? description, bool completed, bool imported,
        CancellationToken cancellationToken);

    /// <summary>Null when the item was deleted.</summary>
    Task<MirrorItem?> ReadAsync(Guid workspaceId, Guid itemId, CancellationToken cancellationToken);

    /// <summary>An archived or deleted item is left alone. Returns the item as it now is.</summary>
    Task<MirrorItem?> ApplyAsync(MirrorActor actor, Guid itemId, MirrorItemChange change, CancellationToken cancellationToken);
}

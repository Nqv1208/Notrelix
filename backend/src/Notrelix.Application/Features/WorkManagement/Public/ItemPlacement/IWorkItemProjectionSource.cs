namespace Notrelix.Application.Features.WorkManagement.Public.ItemPlacement;

/// <summary>
/// Producer-owned minimal placement snapshot for one Work item. Returns only
/// the current placement facts a consumer-owned projection needs; never
/// Domain aggregates or persistence types.
/// </summary>
public sealed record WorkItemPlacementSnapshot(
    Guid AccountId,
    Guid ItemId,
    Guid BoardId,
    Guid GroupId,
    bool IsArchived,
    long Revision,
    DateTimeOffset LastOccurredAt);

/// <summary>
/// Producer-owned rebuild source for consumer-owned Work placement
/// projections. Rebuild is a producer snapshot read — not outbox replay and
/// not foreign table access.
/// </summary>
public interface IWorkItemProjectionSource
{
    Task<IReadOnlyList<WorkItemPlacementSnapshot>> GetWorkspacePlacementsAsync(
        Guid workspaceId,
        CancellationToken cancellationToken);

    Task<WorkItemPlacementSnapshot?> GetItemPlacementAsync(
        Guid workspaceId,
        Guid itemId,
        CancellationToken cancellationToken);

    /// <summary>
    /// The current placement of the item's own sub-items. They follow a parent to another board without a fact of their
    /// own, so a consumer of the parent's move reads them here.
    /// </summary>
    Task<IReadOnlyList<WorkItemPlacementSnapshot>> GetSubItemPlacementsAsync(
        Guid workspaceId,
        Guid parentItemId,
        CancellationToken cancellationToken);

    /// <summary>
    /// The items that went to the trash at or after <paramref name="since"/>. A reconcile uses it to tell a removal that
    /// is still on its way to the projection from a row that should have gone long ago.
    /// </summary>
    Task<IReadOnlyCollection<Guid>> GetItemsRemovedSinceAsync(
        Guid workspaceId,
        DateTimeOffset since,
        CancellationToken cancellationToken);
}

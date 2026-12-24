using Notrelix.Application.Features.WorkManagement.Public.ItemPlacement;

namespace Notrelix.Application.Features.Analytics.Abstractions;

/// <summary>
/// Analytics-owned runtime adapter seam over the producer-owned placement
/// facts. The placement service reads the current placement of the item a fact
/// names, and the rebuild and the reconcile read the whole Workspace. The
/// adapter consumer never touches Work persistence: Infrastructure wires this
/// port to a delegate adapter that reaches the producer-owned Public
/// <see cref="IWorkItemProjectionSource"/> contract.
/// </summary>
public interface IWorkItemProjectionSourceAdapter
{
    Task<IReadOnlyList<WorkItemPlacementSnapshot>> GetWorkspacePlacementsAsync(
        Guid workspaceId,
        CancellationToken cancellationToken);

    Task<WorkItemPlacementSnapshot?> GetItemPlacementAsync(
        Guid workspaceId,
        Guid itemId,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<WorkItemPlacementSnapshot>> GetSubItemPlacementsAsync(
        Guid workspaceId,
        Guid parentItemId,
        CancellationToken cancellationToken);

    Task<IReadOnlyCollection<Guid>> GetItemsRemovedSinceAsync(
        Guid workspaceId,
        DateTimeOffset since,
        CancellationToken cancellationToken);
}

namespace Notrelix.Application.Features.Analytics.Abstractions;

/// <summary>
/// Orders the writers of the placement projection. A writer reads the producer and then writes what it read, so two
/// writers must not interleave: without the lock, an item read before its deletion could be written back after it.
/// <para>
/// A live fact locks its item and shares the workspace, so facts about different items run side by side. A rebuild takes
/// the whole workspace: facts wait for it and then apply on top of it.
/// </para>
/// </summary>
/// <remarks>
/// A lock is held until the active transaction ends; there is no manual release. Take it before reading the producer.
/// Implementations must fail when no transaction is active rather than lock outside it.
/// </remarks>
public interface IPlacementProjectionLock
{
    Task AcquireItemAsync(Guid workspaceId, Guid itemId, CancellationToken cancellationToken);

    Task AcquireWorkspaceAsync(Guid workspaceId, CancellationToken cancellationToken);
}

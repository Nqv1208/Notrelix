using Notrelix.Application.Features.Analytics.Abstractions;
using Notrelix.Application.Features.Analytics.Projections.WorkItemPlacement;
using Notrelix.Application.Features.WorkManagement.Public.ItemPlacement;

namespace Notrelix.Application.Features.Analytics.Placements.Services;

/// <summary>
/// Analytics-owned placement projection maintenance. A live fact says that an item changed; the service then reads the
/// item's current placement from the producer and makes the row equal to it. It does not apply the fact's own payload,
/// because each payload is only part of a placement (a move does not say whether the item is archived, an archive does
/// not say where it is), so two facts that arrive in the wrong order would each keep a half of the truth for good.
/// Reading the producer makes a repeated, late or out-of-order fact end at the same row, and any later fact repairs a
/// missed one. The rebuild does the same for the whole Workspace. Writers are ordered by <see cref="IPlacementProjectionLock"/>.
/// </summary>
public sealed class WorkspaceWorkItemPlacementService
{
    private readonly IReportingDbContext _context;
    private readonly IWorkItemProjectionSourceAdapter _source;
    private readonly IPlacementProjectionLock _lock;

    public WorkspaceWorkItemPlacementService(
        IReportingDbContext context,
        IWorkItemProjectionSourceAdapter source,
        IPlacementProjectionLock projectionLock)
    {
        _context = context;
        _source = source;
        _lock = projectionLock;
    }

    /// <summary>
    /// Makes the item's row equal to the producer: added, corrected, or removed when the producer no longer has the item
    /// (it is in the trash or gone). Returns false when the row was already right.
    /// </summary>
    public async Task<bool> SyncItemAsync(Guid workspaceId, Guid itemId, CancellationToken cancellationToken)
    {
        await _lock.AcquireItemAsync(workspaceId, itemId, cancellationToken);

        var source = await _source.GetItemPlacementAsync(workspaceId, itemId, cancellationToken);
        var row = await _context.WorkspaceWorkItemPlacements
            .FirstOrDefaultAsync(p => p.WorkspaceId == workspaceId && p.ItemId == itemId, cancellationToken);

        if (source is null)
        {
            if (row is null)
                return false;

            _context.WorkspaceWorkItemPlacements.Remove(row);
            return true;
        }

        if (row is null)
        {
            _context.WorkspaceWorkItemPlacements.Add(Project(workspaceId, source));
            return true;
        }

        return Reconcile(row, source);
    }

    /// <summary>
    /// The same for an item and its own sub-items: a sub-item follows its parent to another board without a fact of its own.
    /// </summary>
    public async Task SyncItemWithSubItemsAsync(Guid workspaceId, Guid itemId, CancellationToken cancellationToken)
    {
        await SyncItemAsync(workspaceId, itemId, cancellationToken);

        // Read after the parent's lock; id order keeps two facts about one family from waiting on each other.
        var subItems = await _source.GetSubItemPlacementsAsync(workspaceId, itemId, cancellationToken);
        foreach (var subItem in subItems.OrderBy(s => s.ItemId))
            await SyncItemAsync(workspaceId, subItem.ItemId, cancellationToken);
    }

    /// <summary>
    /// Makes the whole Workspace's rows equal to the producer and returns how many items the producer has. Rows are
    /// changed in place in the caller's transaction, so a reader sees the old figures until it commits and never an
    /// empty projection. Facts that arrive meanwhile wait for the workspace lock and apply afterwards.
    /// </summary>
    public async Task<int> RebuildWorkspaceAsync(Guid workspaceId, CancellationToken cancellationToken)
    {
        // Before the producer is read: an item deleted after the read would otherwise be written back.
        await _lock.AcquireWorkspaceAsync(workspaceId, cancellationToken);

        var snapshot = await _source.GetWorkspacePlacementsAsync(workspaceId, cancellationToken);
        var rows = await _context.WorkspaceWorkItemPlacements
            .Where(p => p.WorkspaceId == workspaceId)
            .ToListAsync(cancellationToken);

        var byItem = snapshot.ToDictionary(s => s.ItemId);
        foreach (var row in rows)
        {
            if (byItem.Remove(row.ItemId, out var source))
                Reconcile(row, source);
            else
                _context.WorkspaceWorkItemPlacements.Remove(row);
        }

        foreach (var source in byItem.Values)
            _context.WorkspaceWorkItemPlacements.Add(Project(workspaceId, source));

        return snapshot.Count;
    }

    /// <summary>
    /// Compares the Workspace's rows with the producer and changes nothing. Only what a figure is made of counts as a
    /// difference (board, group, archive state): the revision moves with every edit of an item, for example a rename.
    /// A difference on an item that changed at or after <paramref name="settledBefore"/> is reported as settling.
    /// </summary>
    public async Task<PlacementComparison> CompareWorkspaceAsync(
        Guid workspaceId, DateTimeOffset settledBefore, CancellationToken cancellationToken)
    {
        var rows = await _context.WorkspaceWorkItemPlacements.AsNoTracking()
            .Where(p => p.WorkspaceId == workspaceId)
            .ToListAsync(cancellationToken);
        var snapshot = await _source.GetWorkspacePlacementsAsync(workspaceId, cancellationToken);

        var drift = new List<PlacementDriftRow>();
        var settling = 0;
        void Found(Guid itemId, Guid boardId, PlacementDriftKind kind, bool recent)
        {
            if (recent) settling++;
            else drift.Add(new PlacementDriftRow(itemId, boardId, kind));
        }

        var byItem = snapshot.ToDictionary(s => s.ItemId);
        var orphans = new List<WorkspaceWorkItemPlacementProjection>();
        foreach (var row in rows)
        {
            if (!byItem.Remove(row.ItemId, out var source))
                orphans.Add(row);
            else if (row.BoardId != source.BoardId || row.GroupId != source.GroupId || row.IsArchived != source.IsArchived)
                Found(source.ItemId, source.BoardId, PlacementDriftKind.Stale, source.LastOccurredAt >= settledBefore);
        }

        foreach (var source in byItem.Values)
            Found(source.ItemId, source.BoardId, PlacementDriftKind.Missing, source.LastOccurredAt >= settledBefore);

        if (orphans.Count > 0)
        {
            var removed = (await _source.GetItemsRemovedSinceAsync(workspaceId, settledBefore, cancellationToken)).ToHashSet();
            foreach (var row in orphans)
                Found(row.ItemId, row.BoardId, PlacementDriftKind.Extra, removed.Contains(row.ItemId));
        }

        return new PlacementComparison(snapshot.Count, rows.Count, drift, settling);
    }

    private static WorkspaceWorkItemPlacementProjection Project(Guid workspaceId, WorkItemPlacementSnapshot source) =>
        WorkspaceWorkItemPlacementProjection.Upsert(
            source.AccountId, workspaceId, source.ItemId, source.BoardId, source.GroupId, source.IsArchived,
            source.Revision, source.LastOccurredAt);

    private static bool Reconcile(WorkspaceWorkItemPlacementProjection row, WorkItemPlacementSnapshot source) =>
        row.Reconcile(source.BoardId, source.GroupId, source.IsArchived, source.Revision, source.LastOccurredAt);
}

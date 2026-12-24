using System.Linq.Expressions;
using Notrelix.Application.Features.WorkManagement.Abstractions;
using Notrelix.Application.Features.WorkManagement.Public.ItemPlacement;
using Notrelix.Domain.WorkManagement.Items;

namespace Notrelix.Application.Features.WorkManagement.BoardItems.Services;

/// <summary>
/// Producer-owned implementation of the Work placement projection source.
/// Reads only the producer's own persistence and returns the minimal
/// placement snapshot a consumer-owned projection needs. Consumers never
/// reach this persistence directly.
/// </summary>
public sealed class WorkItemProjectionSourceService : IWorkItemProjectionSource
{
    private readonly IWorkManagementDbContext _context;

    public WorkItemProjectionSourceService(IWorkManagementDbContext context)
    {
        _context = context;
    }

    public async Task<IReadOnlyList<WorkItemPlacementSnapshot>> GetWorkspacePlacementsAsync(
        Guid workspaceId,
        CancellationToken cancellationToken) =>
        await Placements(item => item.WorkspaceId == workspaceId).ToListAsync(cancellationToken);

    public Task<WorkItemPlacementSnapshot?> GetItemPlacementAsync(
        Guid workspaceId,
        Guid itemId,
        CancellationToken cancellationToken) =>
        Placements(item => item.WorkspaceId == workspaceId && item.Id == itemId).FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<WorkItemPlacementSnapshot>> GetSubItemPlacementsAsync(
        Guid workspaceId,
        Guid parentItemId,
        CancellationToken cancellationToken) =>
        await Placements(item => item.WorkspaceId == workspaceId && item.ParentItemId == parentItemId).ToListAsync(cancellationToken);

    public async Task<IReadOnlyCollection<Guid>> GetItemsRemovedSinceAsync(
        Guid workspaceId,
        DateTimeOffset since,
        CancellationToken cancellationToken) =>
        // The trash is hidden by the soft-delete filter; the workspace is named here and row-level security still applies.
        await _context.BoardItems
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(item => item.WorkspaceId == workspaceId && item.DeletedAt != null && item.DeletedAt >= since)
            .Select(item => item.Id)
            .ToListAsync(cancellationToken);

    private IQueryable<WorkItemPlacementSnapshot> Placements(Expression<Func<BoardItem, bool>> where) =>
        _context.BoardItems
            .AsNoTracking()
            .Where(where)
            .Select(item => new WorkItemPlacementSnapshot(
                item.AccountId,
                item.Id,
                item.BoardId,
                item.GroupId,
                item.IsArchived,
                item.Version,
                item.UpdatedAt ?? item.CreatedAt));
}

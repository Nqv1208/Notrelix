using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Governance.Public.Visibility;
using Notrelix.Application.Features.WorkManagement.Abstractions;

namespace Notrelix.Application.Features.WorkManagement.BoardItems.Queries.ListPageLinkedItems;

/// <summary>A board item linked to the page that the caller may open.</summary>
public record PageLinkedItemDto(Guid ItemId, Guid BoardId, DateTimeOffset LinkedAt);

/// <summary>The linked items the caller sees, and how many more are linked that they may not see or that are gone (shown as locked rows without a name).</summary>
public record PageLinkedItemListDto(IReadOnlyList<PageLinkedItemDto> Items, int HiddenCount);

/// <summary>The reverse of <c>ListBoardItemPageLinksQuery</c>: the "Related work" card of a page. Work Management owns the link; the page only reads it.</summary>
public record ListPageLinkedItemsQuery(Guid PageId) : IQuery<Result<PageLinkedItemListDto>>, IAuthenticatedRequest, IReadRequest, IResourceScopedRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ViewPage;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("documents.page"), PageId);
}

public class ListPageLinkedItemsQueryHandler(
    IWorkManagementDbContext context,
    ICurrentRequestContext requestContext,
    IResourceVisibility visibility) : IRequestHandler<ListPageLinkedItemsQuery, Result<PageLinkedItemListDto>>
{
    /// <summary>The most links one answer reads; the card is a short list, never a page of the whole workspace.</summary>
    public const int MaxLinks = 200;

    public async Task<Result<PageLinkedItemListDto>> Handle(ListPageLinkedItemsQuery request, CancellationToken ct)
    {
        var workspaceId = requestContext.RequireWorkspaceId();
        var pageKind = ResourceKind.Create("documents.page");
        // shortcut: no index on target_id; the workspace filter bounds the scan. Add (workspace_id, target_id) if pages gather many links.
        var links = (await context.BoardItemLinks.AsNoTracking()
                .Where(l => l.WorkspaceId == workspaceId && l.Target.ResourceId == request.PageId)
                .OrderBy(l => l.CreatedAt)
                .Take(MaxLinks)
                .ToListAsync(ct))
            .Where(l => l.Target.Kind == pageKind)
            .ToList();
        if (links.Count == 0)
            return Result<PageLinkedItemListDto>.Success(new PageLinkedItemListDto([], 0));

        var itemIds = links.Select(l => l.SourceItemId).Distinct().ToList();
        var visibleBoards = (await visibility.VisibleBoardIdsAsync(workspaceId, requestContext.UserId, ct)).ToHashSet();
        // A deleted item, or one on a board the caller cannot see, is counted and never named (DCREQ127).
        var readable = (await context.BoardItems.AsNoTracking()
                .Where(i => itemIds.Contains(i.Id) && i.WorkspaceId == workspaceId && i.DeletedAt == null)
                .Select(i => new { i.Id, i.BoardId })
                .ToListAsync(ct))
            .Where(i => visibleBoards.Contains(i.BoardId))
            .ToDictionary(i => i.Id, i => i.BoardId);

        var items = links
            .Where(l => readable.ContainsKey(l.SourceItemId))
            .DistinctBy(l => l.SourceItemId)
            .Select(l => new PageLinkedItemDto(l.SourceItemId, readable[l.SourceItemId], l.CreatedAt))
            .ToList();

        return Result<PageLinkedItemListDto>.Success(new PageLinkedItemListDto(items, itemIds.Count - items.Count));
    }
}

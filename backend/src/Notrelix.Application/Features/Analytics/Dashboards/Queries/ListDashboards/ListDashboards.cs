using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Analytics.Abstractions;
using Notrelix.Application.Features.Analytics.Dashboards.DTOs;
using Notrelix.Application.Features.Analytics.Dashboards.Services;
using Notrelix.Domain.Analytics.Dashboards;

namespace Notrelix.Application.Features.Analytics.Dashboards.Queries.ListDashboards;

/// <summary>
/// Lists the Active dashboards the caller may open in a Workspace: their own, and the ones other members made
/// Workspace-visible. Archived dashboards are listed only when asked for (<c>Archived</c>) and then only the caller's own,
/// so the owner can restore one; another member's archived dashboard is never listed. Newest first, as a cursor page
/// (default 50, max 200).
/// </summary>
public sealed record ListDashboardsQuery(Guid WorkspaceId, string? Cursor = null, int? Limit = null, bool Archived = false)
    : IQuery<Result<CursorPage<DashboardSummaryDto>>>, IReadRequest, IWorkspaceRequest, IAuthenticatedRequest, IRequirePermission
{
    public const int DefaultLimit = 50;
    public const int MaxLimit = 200;

    public PermissionAction Action => PermissionAction.ViewWorkspace;
    public ResourceRef? Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId, WorkspaceId);
}

public sealed class ListDashboardsQueryHandler : IRequestHandler<ListDashboardsQuery, Result<CursorPage<DashboardSummaryDto>>>
{
    private readonly IReportingDbContext _context;
    private readonly ICurrentRequestContext _requestContext;
    private readonly IActorLookupService _actors;

    public ListDashboardsQueryHandler(IReportingDbContext context, ICurrentRequestContext requestContext, IActorLookupService actors)
    {
        _context = context;
        _requestContext = requestContext;
        _actors = actors;
    }

    public async Task<Result<CursorPage<DashboardSummaryDto>>> Handle(ListDashboardsQuery request, CancellationToken cancellationToken)
    {
        var limit = request.Limit ?? ListDashboardsQuery.DefaultLimit;
        var userId = _requestContext.UserId;

        var status = request.Archived ? DashboardStatus.Archived : DashboardStatus.Active;
        var readable = request.Archived
            ? DashboardOwnership.OwnedBy(_context, request.WorkspaceId, userId)
            : DashboardOwnership.OpenableBy(_context, request.WorkspaceId, userId);
        var active = await readable
            .AsNoTracking()
            .Where(d => d.Status == status)
            .ToListAsync(cancellationToken);

        // Newest first, with the id as the tie-break so the order is total and the cursor is exact.
        IEnumerable<Dashboard> ordered = active
            .OrderByDescending(d => d.CreatedAt)
            .ThenByDescending(d => d.Id);

        if (DashboardCursor.TryDecode(request.Cursor, out var after))
        {
            ordered = active
                .Where(d => d.CreatedAt < after.CreatedAt
                            || (d.CreatedAt == after.CreatedAt && d.Id.CompareTo(after.Id) < 0))
                .OrderByDescending(d => d.CreatedAt)
                .ThenByDescending(d => d.Id);
        }

        var rows = ordered.Take(limit + 1).ToList();
        var hasMore = rows.Count > limit;
        var pageRows = rows.Take(limit).ToList();
        var pageIds = pageRows.Select(d => d.Id).ToList();
        var counts = await _context.Dashboards
            .AsNoTracking()
            .Where(d => pageIds.Contains(d.Id))
            .Select(d => new { d.Id, Count = d.Widgets.Count })
            .ToDictionaryAsync(x => x.Id, x => x.Count, cancellationToken);
        var ownerIds = pageRows.Select(DashboardOwnership.OwnerOf).OfType<Guid>().Distinct().ToList();
        var names = ownerIds.Count == 0
            ? new Dictionary<Guid, string>()
            : (await _actors.FindManyAsync(ownerIds, cancellationToken)).ToDictionary(a => a.UserId, a => a.Name);
        var page = pageRows.Select(d =>
        {
            var owner = DashboardOwnership.OwnerOf(d);
            return new DashboardSummaryDto(
                d.Id,
                d.Name,
                d.Visibility.ToString(),
                d.Status.ToString(),
                owner,
                owner is { } id ? names.GetValueOrDefault(id) : null,
                owner == userId,
                counts.GetValueOrDefault(d.Id),
                d.Version,
                d.CreatedAt,
                d.UpdatedAt);
        }).ToList();

        var nextCursor = hasMore ? DashboardCursor.Encode(rows[limit - 1].CreatedAt, rows[limit - 1].Id) : null;
        return Result<CursorPage<DashboardSummaryDto>>.Success(new CursorPage<DashboardSummaryDto>(page, nextCursor));
    }
}

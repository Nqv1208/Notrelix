using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Analytics.Placements.Services;
using Notrelix.Application.Features.Governance.Public.Visibility;

namespace Notrelix.Application.Features.Analytics.Placements.Queries.GetPlacementDrift;

/// <param name="Kind"><c>Missing</c> (the board has the item, the projection does not), <c>Extra</c> (the projection
/// still has an item that is deleted) or <c>Stale</c> (counted in another board, group or archive state).</param>
public sealed record PlacementDriftRowDto(Guid ItemId, Guid BoardId, PlacementDriftKind Kind);

/// <param name="InSync">True when no settled row differs.</param>
/// <param name="Settling">Rows that differ but changed in the last minutes, so their fact may still be on its way.</param>
/// <param name="Rows">The differing rows by name, at most 100 and only on Boards the caller may read; the counts cover all.</param>
public sealed record PlacementDriftDto(
    DateTimeOffset CheckedAt,
    bool InSync,
    int SourceRows,
    int ProjectedRows,
    int Missing,
    int Extra,
    int Stale,
    int Settling,
    IReadOnlyList<PlacementDriftRowDto> Rows);

/// <summary>
/// Compares the placement projection of one Workspace with the boards and names what differs. It changes nothing; the
/// rebuild is the repair, and it asks for the same permission.
/// </summary>
public sealed record GetPlacementDriftQuery(Guid WorkspaceId)
    : IQuery<Result<PlacementDriftDto>>, IAuthenticatedRequest, IReadRequest, IWorkspaceRequest, IRequirePermission
{
    public const int MaxRows = 100;

    public PermissionAction Action => PermissionAction.ManageWorkspaceSettings;
    public ResourceRef Resource =>
        ResourceRef.Create(ResourceKind.Create("analytics.placement"), WorkspaceId, WorkspaceId);
}

public sealed class GetPlacementDriftQueryHandler : IRequestHandler<GetPlacementDriftQuery, Result<PlacementDriftDto>>
{
    private readonly WorkspaceWorkItemPlacementService _service;
    private readonly IResourceVisibility _visibility;
    private readonly ICurrentRequestContext _requestContext;
    private readonly IDateTimeProvider _clock;

    public GetPlacementDriftQueryHandler(
        WorkspaceWorkItemPlacementService service,
        IResourceVisibility visibility,
        ICurrentRequestContext requestContext,
        IDateTimeProvider clock)
    {
        _service = service;
        _visibility = visibility;
        _requestContext = requestContext;
        _clock = clock;
    }

    public async Task<Result<PlacementDriftDto>> Handle(GetPlacementDriftQuery request, CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        var found = await _service.CompareWorkspaceAsync(request.WorkspaceId, now - PlacementComparison.SettleTime, cancellationToken);

        IReadOnlyList<PlacementDriftRowDto> rows = [];
        if (found.Drift.Count > 0)
        {
            // The caller manages the Workspace but may not read every Private Board, so such a row is counted and not named.
            var userId = _requestContext.UserId;
            var readable = (await _visibility.VisibleBoardIdsAsync(request.WorkspaceId, userId, cancellationToken))
                .Concat(await _visibility.VisibleArchivedBoardIdsAsync(request.WorkspaceId, userId, cancellationToken))
                .ToHashSet();
            rows = found.Drift.Where(d => readable.Contains(d.BoardId))
                .OrderBy(d => d.Kind).ThenBy(d => d.ItemId)
                .Take(GetPlacementDriftQuery.MaxRows)
                .Select(d => new PlacementDriftRowDto(d.ItemId, d.BoardId, d.Kind))
                .ToList();
        }

        return Result<PlacementDriftDto>.Success(new PlacementDriftDto(
            now, found.Drift.Count == 0, found.SourceRows, found.ProjectedRows,
            found.Count(PlacementDriftKind.Missing), found.Count(PlacementDriftKind.Extra), found.Count(PlacementDriftKind.Stale),
            found.Settling, rows));
    }
}

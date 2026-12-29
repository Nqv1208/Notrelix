using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Analytics.Abstractions;
using Notrelix.Application.Features.Governance.Public.Visibility;
using Notrelix.Domain.Analytics.Metrics;

namespace Notrelix.Application.Features.Analytics.Metrics.Queries.GetWorkItemCount;

/// <param name="BoardId">Set on a <c>board</c> or <c>group</c> row.</param>
/// <param name="GroupId">Set on a <c>group</c> row.</param>
/// <param name="Active">Null when the archive state asked for is <c>archived</c>.</param>
/// <param name="Archived">Null when the archive state asked for is <c>active</c>.</param>
public sealed record WorkItemCountRowDto(Guid? BoardId, Guid? GroupId, int? Active, int? Archived);

/// <param name="State"><c>Available</c>, or <c>Unavailable</c> when the placement projection holds nothing for the workspace: never 0.</param>
/// <param name="ProjectedThrough">The newest placement fact the figures include; null when unavailable.</param>
public sealed record WorkItemCountDto(
    string MetricId,
    int MetricVersion,
    string State,
    string Freshness,
    DateTimeOffset GeneratedAt,
    DateTimeOffset? ProjectedThrough,
    string Archive,
    string GroupBy,
    int? Active,
    int? Archived,
    IReadOnlyList<WorkItemCountRowDto> Rows);

/// <summary>
/// <c>work-item-count:v1</c>: items counted by placement from the Analytics placement projection, limited to the
/// Boards the caller may read. <c>Archive</c> is <c>active</c>, <c>archived</c> or <c>all</c>; <c>GroupBy</c> is
/// <c>none</c>, <c>board</c> or <c>group</c>. A date range is refused: the Metric has no time basis.
/// </summary>
public record GetWorkItemCountQuery(Guid WorkspaceId, string? Archive = null, string? GroupBy = null, bool DateRange = false)
    : IQuery<Result<WorkItemCountDto>>, IAuthenticatedRequest, IReadRequest, IWorkspaceRequest, IRequirePermission
{
    public static readonly string[] ArchiveStates = ["active", "archived", "all"];
    public static readonly string[] Groupings = ["none", "board", "group"];

    Guid IWorkspaceRequest.WorkspaceId => WorkspaceId;
    PermissionAction IRequirePermission.Action => PermissionAction.ViewWorkspace;
    ResourceRef IRequirePermission.Resource =>
        ResourceRef.Create(ResourceKind.Create("analytics.placement"), WorkspaceId, WorkspaceId);
}

public class GetWorkItemCountQueryValidator : AbstractValidator<GetWorkItemCountQuery>
{
    public GetWorkItemCountQueryValidator()
    {
        RuleFor(x => x.WorkspaceId).NotEmpty();
        RuleFor(x => x.Archive).Must(a => a is null || GetWorkItemCountQuery.ArchiveStates.Contains(a))
            .WithMessage("Archive must be active, archived or all.");
        RuleFor(x => x.GroupBy).Must(g => g is null || GetWorkItemCountQuery.Groupings.Contains(g))
            .WithMessage("GroupBy must be none, board or group.");
        RuleFor(x => x.DateRange).Equal(false)
            .WithMessage("work-item-count has no time basis; a date range is not accepted.");
    }
}

public class GetWorkItemCountQueryHandler : IRequestHandler<GetWorkItemCountQuery, Result<WorkItemCountDto>>
{
    private readonly IReportingDbContext _context;
    private readonly IResourceVisibility _visibility;
    private readonly ICurrentRequestContext _requestContext;
    private readonly IDateTimeProvider _clock;

    public GetWorkItemCountQueryHandler(
        IReportingDbContext context,
        IResourceVisibility visibility,
        ICurrentRequestContext requestContext,
        IDateTimeProvider clock)
    {
        _context = context;
        _visibility = visibility;
        _requestContext = requestContext;
        _clock = clock;
    }

    public async Task<Result<WorkItemCountDto>> Handle(GetWorkItemCountQuery request, CancellationToken ct)
    {
        var archive = request.Archive ?? "all";
        var groupBy = request.GroupBy ?? "none";
        var metric = MetricCatalog.Registry.Latest().Single(d => d.Id == MetricCatalog.WorkItemCountId);

        var all = _context.WorkspaceWorkItemPlacements.AsNoTracking().Where(p => p.WorkspaceId == request.WorkspaceId);
        var projectedThrough = await all.MaxAsync(p => (DateTimeOffset?)p.LastOccurredAt, ct);
        if (projectedThrough is null)
            return Result<WorkItemCountDto>.Success(Dto(metric, "Unavailable", null, archive, groupBy, null, null, []));

        var userId = _requestContext.UserId;
        var boards = (await _visibility.VisibleBoardIdsAsync(request.WorkspaceId, userId, ct))
            .Concat(await _visibility.VisibleArchivedBoardIdsAsync(request.WorkspaceId, userId, ct))
            .Distinct()
            .ToList();

        // One row per placement group (bounded by boards x groups), folded in memory into the asked grouping.
        var cells = await all.Where(p => boards.Contains(p.BoardId))
            .GroupBy(p => new { p.BoardId, p.GroupId, p.IsArchived })
            .Select(g => new { g.Key.BoardId, g.Key.GroupId, g.Key.IsArchived, Count = g.Count() })
            .ToListAsync(ct);

        var wantActive = archive != "archived";
        var wantArchived = archive != "active";
        int? Active(IEnumerable<int> counts) => wantActive ? counts.Sum() : null;
        int? Archived(IEnumerable<int> counts) => wantArchived ? counts.Sum() : null;

        var rows = groupBy == "none"
            ? []
            : cells
                .GroupBy(c => (BoardId: c.BoardId, GroupId: groupBy == "group" ? c.GroupId : (Guid?)null))
                .OrderBy(g => g.Key.BoardId).ThenBy(g => g.Key.GroupId)
                .Select(g => new WorkItemCountRowDto(
                    g.Key.BoardId, g.Key.GroupId,
                    Active(g.Where(c => !c.IsArchived).Select(c => c.Count)),
                    Archived(g.Where(c => c.IsArchived).Select(c => c.Count))))
                .ToList();

        return Result<WorkItemCountDto>.Success(Dto(
            metric, "Available", projectedThrough, archive, groupBy,
            Active(cells.Where(c => !c.IsArchived).Select(c => c.Count)),
            Archived(cells.Where(c => c.IsArchived).Select(c => c.Count)),
            rows));
    }

    private WorkItemCountDto Dto(
        MetricDefinition metric, string state, DateTimeOffset? through, string archive, string groupBy,
        int? active, int? archived, IReadOnlyList<WorkItemCountRowDto> rows) =>
        new(metric.Id, metric.Version, state, metric.Freshness.ToString(), _clock.UtcNow, through, archive, groupBy, active, archived, rows);
}

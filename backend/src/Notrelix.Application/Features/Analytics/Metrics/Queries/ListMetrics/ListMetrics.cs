using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Governance.Public.Visibility;
using Notrelix.Domain.Analytics.Metrics;
using Notrelix.Domain.Analytics.Sources;

namespace Notrelix.Application.Features.Analytics.Metrics.Queries.ListMetrics;

/// <param name="Id">Metric id, for example <c>items-by-status</c>; with <paramref name="Version"/> it names the meaning.</param>
/// <param name="Source">The context that owns the facts, for example <c>WorkManagement</c>.</param>
/// <param name="Freshness"><c>Live</c> or <c>Projected</c>.</param>
public sealed record MetricDto(
    string Id,
    int Version,
    string Name,
    string Meaning,
    string Unit,
    string Source,
    string Aggregation,
    IReadOnlyList<string> Filters,
    string TimeBasis,
    string TimeZone,
    string Freshness,
    string ZeroRule);

public sealed record MetricCatalogDto(IReadOnlyList<MetricDto> Metrics);

/// <summary>
/// The released Metrics a member may build a widget on (the newest version of each). A Metric whose source the caller
/// cannot read is left out, not shown empty: a Work Management Metric needs at least one Board the caller may read.
/// An optional search text matches the name and meaning.
/// </summary>
public record ListMetricsQuery(Guid WorkspaceId, string? Search = null)
    : IQuery<Result<MetricCatalogDto>>, IAuthenticatedRequest, IReadRequest, IWorkspaceRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ViewWorkspace;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId, WorkspaceId);
}

public class ListMetricsQueryHandler : IRequestHandler<ListMetricsQuery, Result<MetricCatalogDto>>
{
    private readonly IResourceVisibility _visibility;
    private readonly ICurrentRequestContext _requestContext;

    public ListMetricsQueryHandler(IResourceVisibility visibility, ICurrentRequestContext requestContext)
    {
        _visibility = visibility;
        _requestContext = requestContext;
    }

    public async Task<Result<MetricCatalogDto>> Handle(ListMetricsQuery request, CancellationToken ct)
    {
        var boards = await _visibility.VisibleBoardIdsAsync(request.WorkspaceId, _requestContext.UserId, ct);
        var readable = new HashSet<string>();
        if (boards.Count > 0) readable.Add("WorkManagement");

        var search = request.Search?.Trim();
        var metrics = MetricCatalog.Registry.Latest()
            .Where(d => readable.Contains(OwnerOf(d)))
            .Where(d => string.IsNullOrEmpty(search)
                || d.Name.Contains(search, StringComparison.OrdinalIgnoreCase)
                || d.Meaning.Contains(search, StringComparison.OrdinalIgnoreCase))
            .Select(d => new MetricDto(
                d.Id, d.Version, d.Name, d.Meaning, d.Unit, OwnerOf(d), d.Aggregation, d.Filters,
                d.TimeBasis, d.TimeZone, d.Freshness.ToString(), d.ZeroRule))
            .ToList();

        return Result<MetricCatalogDto>.Success(new MetricCatalogDto(metrics));
    }

    private static string OwnerOf(MetricDefinition metric) => AnalyticalSourceCatalog.Registry.Find(metric.Source)!.Owner;
}

using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Analytics.Abstractions;
using Notrelix.Application.Features.Analytics.Dashboards.DTOs;
using Notrelix.Application.Features.Analytics.Dashboards.Services;
using Notrelix.Application.Features.Analytics.Reports;
using Notrelix.Application.Features.Analytics.Snapshots.Services;
using Notrelix.Application.Features.Governance.Public.Visibility;
using Notrelix.Application.Features.WorkManagement.Public.BoardTitles;
using Notrelix.Domain.Analytics.Metrics;

namespace Notrelix.Application.Features.Analytics.Snapshots.Queries.GetDashboardSnapshot;

public sealed record SnapshotFiguresDto(
    int BoardCount,
    bool SomeBoardsHidden,
    int? Total,
    int? Done,
    IReadOnlyList<ReportStatusDto>? ByStatus,
    IReadOnlyList<WidgetWeekDto>? Weeks,
    IReadOnlyList<ReportAssigneeDto>? ByAssignee,
    int? OverdueTotal);

/// <param name="State"><c>Ready</c>, or <c>NotReadable</c> when the reader can no longer read a board the figures count: no figure is sent.</param>
/// <param name="Notes">
/// What to say beside the figures. <c>SourceDeleted</c>: a counted board was deleted since, so today's figures leave it out and these
/// keep it. <c>SourcesNotRecorded</c>: the row is older than the record of its boards, so a deletion cannot be told.
/// <c>MetricVersionChanged</c>: the Metric means something else today, so the two are not comparable.
/// </param>
/// <param name="SourceCutoff">The moment the figures speak of.</param>
public sealed record DashboardSnapshotDto(
    Guid Id,
    Guid DashboardId,
    Guid WidgetId,
    string Title,
    string WidgetType,
    string State,
    IReadOnlyList<string> Notes,
    int DeletedBoards,
    WidgetMetricDto Metric,
    DateTimeOffset SourceCutoff,
    DateTimeOffset CapturedAt,
    int SchemaVersion,
    SnapshotFiguresDto? Figures);

/// <summary>
/// One snapshot of a dashboard the caller owns, read with the schema it was stored with. The figures are the recorded ones: nothing
/// is counted again, and what changed since is said in the notes. Names of people are looked up now.
/// </summary>
public sealed record GetDashboardSnapshotQuery(Guid WorkspaceId, Guid DashboardId, Guid SnapshotId)
    : IQuery<Result<DashboardSnapshotDto>>, IAuthenticatedRequest, IReadRequest, IWorkspaceRequest, IRequirePermission
{
    public const string Ready = "Ready";
    public const string NotReadable = "NotReadable";
    public const string SourceDeleted = "SourceDeleted";
    public const string SourcesNotRecorded = "SourcesNotRecorded";
    public const string MetricVersionChanged = "MetricVersionChanged";

    public PermissionAction Action => PermissionAction.ViewWorkspace;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId, WorkspaceId);
}

public sealed class GetDashboardSnapshotQueryHandler : IRequestHandler<GetDashboardSnapshotQuery, Result<DashboardSnapshotDto>>
{
    private readonly IReportingDbContext _context;
    private readonly ICurrentRequestContext _requestContext;
    private readonly IResourceVisibility _visibility;
    private readonly IBoardTitleFacts _boards;
    private readonly IActorLookupService _actors;

    public GetDashboardSnapshotQueryHandler(
        IReportingDbContext context,
        ICurrentRequestContext requestContext,
        IResourceVisibility visibility,
        IBoardTitleFacts boards,
        IActorLookupService actors)
    {
        _context = context;
        _requestContext = requestContext;
        _visibility = visibility;
        _boards = boards;
        _actors = actors;
    }

    public async Task<Result<DashboardSnapshotDto>> Handle(GetDashboardSnapshotQuery request, CancellationToken cancellationToken)
    {
        var userId = _requestContext.UserId;
        var widgetIds = await DashboardOwnership.OwnedBy(_context, request.WorkspaceId, userId)
            .AsNoTracking()
            .Where(d => d.Id == request.DashboardId)
            .Select(d => d.Widgets.Select(w => (Guid?)w.Id).ToList())
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw DashboardOwnership.NotFound(request.DashboardId);

        var snapshot = await _context.ReportingSnapshots.AsNoTracking()
            .FirstOrDefaultAsync(
                s => s.Id == request.SnapshotId && s.WorkspaceId == request.WorkspaceId
                    && widgetIds.Contains(s.SubjectId) && s.MetricId != null,
                cancellationToken)
            ?? throw new NotFoundException(nameof(ReportingSnapshot), request.SnapshotId);

        var content = DashboardWidgetSnapshot.Read(snapshot.Payload);
        var existing = await _boards.TitlesAsync(request.WorkspaceId, content.BoardIds, cancellationToken);
        var readable = (await _visibility.VisibleBoardIdsAsync(request.WorkspaceId, userId, cancellationToken))
            .Concat(await _visibility.VisibleArchivedBoardIdsAsync(request.WorkspaceId, userId, cancellationToken))
            .ToHashSet();
        var deleted = content.BoardIds.Count(id => !existing.ContainsKey(id));
        var state = existing.Keys.All(readable.Contains) ? GetDashboardSnapshotQuery.Ready : GetDashboardSnapshotQuery.NotReadable;

        var latest = MetricCatalog.Registry.Latest().FirstOrDefault(d => d.Id == snapshot.MetricId)?.Version ?? snapshot.MetricVersion!.Value;
        var notes = new List<string>();
        if (deleted > 0) notes.Add(GetDashboardSnapshotQuery.SourceDeleted);
        if (!content.BoardsRecorded) notes.Add(GetDashboardSnapshotQuery.SourcesNotRecorded);
        if (latest != snapshot.MetricVersion) notes.Add(GetDashboardSnapshotQuery.MetricVersionChanged);

        return Result<DashboardSnapshotDto>.Success(new DashboardSnapshotDto(
            snapshot.Id,
            request.DashboardId,
            snapshot.SubjectId!.Value,
            content.Title,
            content.WidgetType,
            state,
            notes,
            deleted,
            new WidgetMetricDto(snapshot.MetricId!, snapshot.MetricVersion!.Value, latest),
            snapshot.SourceCutoff!.Value,
            snapshot.CapturedAt,
            snapshot.SchemaVersion,
            state == GetDashboardSnapshotQuery.Ready ? await FiguresAsync(content.Figures, cancellationToken) : null));
    }

    private async Task<SnapshotFiguresDto> FiguresAsync(SnapshotFigures figures, CancellationToken cancellationToken)
    {
        var people = figures.ByAssignee?.Where(a => a.UserId is not null).Select(a => a.UserId!.Value).Distinct().ToList() ?? [];
        var names = people.Count == 0
            ? new Dictionary<Guid, string>()
            : (await _actors.FindManyAsync(people, cancellationToken)).ToDictionary(a => a.UserId, a => a.Name);
        return new SnapshotFiguresDto(
            figures.BoardCount, figures.SomeBoardsHidden, figures.Total, figures.Done, figures.ByStatus, figures.Weeks,
            figures.ByAssignee?.Select(a => new ReportAssigneeDto(
                a.UserId, a.UserId is { } id ? names.GetValueOrDefault(id) : null, a.Items, a.Open, a.Overdue)).ToList(),
            figures.OverdueTotal);
    }
}

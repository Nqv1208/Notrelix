using System.Buffers.Text;
using System.Globalization;
using System.Text;
using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Analytics.Abstractions;
using Notrelix.Application.Features.Analytics.Dashboards.Services;

namespace Notrelix.Application.Features.Analytics.Snapshots.Queries.ListDashboardSnapshots;

/// <param name="SourceCutoff">The moment the figures speak of.</param>
/// <param name="SchemaVersion">The schema the row was stored with.</param>
public sealed record DashboardSnapshotEntryDto(
    Guid Id, Guid WidgetId, string MetricId, int MetricVersion, DateTimeOffset SourceCutoff, DateTimeOffset CapturedAt, int SchemaVersion);

/// <summary>
/// The snapshots of the widgets a dashboard has now, newest first, one page at a time (default 50, at most 200). Only the owner:
/// the figures were counted over the boards the owner may read. The entries carry no figure; one is read on its own.
/// </summary>
public sealed record ListDashboardSnapshotsQuery(Guid WorkspaceId, Guid DashboardId, string? Cursor = null, int? Limit = null)
    : IQuery<Result<CursorPage<DashboardSnapshotEntryDto>>>, IAuthenticatedRequest, IReadRequest, IWorkspaceRequest, IRequirePermission
{
    public const int DefaultLimit = 50;
    public const int MaxLimit = 200;

    public PermissionAction Action => PermissionAction.ViewWorkspace;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId, WorkspaceId);
}

public sealed class ListDashboardSnapshotsQueryValidator : AbstractValidator<ListDashboardSnapshotsQuery>
{
    public ListDashboardSnapshotsQueryValidator()
    {
        RuleFor(x => x.WorkspaceId).NotEmpty();
        RuleFor(x => x.DashboardId).NotEmpty();
        RuleFor(x => x.Limit).InclusiveBetween(1, ListDashboardSnapshotsQuery.MaxLimit).When(x => x.Limit.HasValue);
        RuleFor(x => x.Cursor)
            .Must(c => SnapshotCursor.TryDecode(c, out _, out _))
            .When(x => !string.IsNullOrEmpty(x.Cursor))
            .WithMessage("Cursor is not a valid snapshot list cursor.");
    }
}

public sealed class ListDashboardSnapshotsQueryHandler
    : IRequestHandler<ListDashboardSnapshotsQuery, Result<CursorPage<DashboardSnapshotEntryDto>>>
{
    private readonly IReportingDbContext _context;
    private readonly ICurrentRequestContext _requestContext;

    public ListDashboardSnapshotsQueryHandler(IReportingDbContext context, ICurrentRequestContext requestContext)
    {
        _context = context;
        _requestContext = requestContext;
    }

    public async Task<Result<CursorPage<DashboardSnapshotEntryDto>>> Handle(
        ListDashboardSnapshotsQuery request, CancellationToken cancellationToken)
    {
        var widgetIds = await DashboardOwnership.OwnedBy(_context, request.WorkspaceId, _requestContext.UserId)
            .AsNoTracking()
            .Where(d => d.Id == request.DashboardId)
            .Select(d => d.Widgets.Select(w => (Guid?)w.Id).ToList())
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw DashboardOwnership.NotFound(request.DashboardId);

        var snapshots = _context.ReportingSnapshots.AsNoTracking()
            .Where(s => s.WorkspaceId == request.WorkspaceId && widgetIds.Contains(s.SubjectId) && s.MetricId != null);
        if (SnapshotCursor.TryDecode(request.Cursor, out var cutoff, out var id))
            snapshots = snapshots.Where(s => s.SourceCutoff < cutoff || (s.SourceCutoff == cutoff && s.Id.CompareTo(id) < 0));

        var limit = request.Limit ?? ListDashboardSnapshotsQuery.DefaultLimit;
        var rows = await snapshots
            .OrderByDescending(s => s.SourceCutoff).ThenByDescending(s => s.Id)
            .Take(limit + 1)
            .Select(s => new DashboardSnapshotEntryDto(
                s.Id, s.SubjectId!.Value, s.MetricId!, s.MetricVersion!.Value, s.SourceCutoff!.Value, s.CapturedAt, s.SchemaVersion))
            .ToListAsync(cancellationToken);

        var page = rows.Take(limit).ToList();
        var next = rows.Count > limit ? SnapshotCursor.Encode(page[^1].SourceCutoff, page[^1].Id) : null;
        return Result<CursorPage<DashboardSnapshotEntryDto>>.Success(new CursorPage<DashboardSnapshotEntryDto>(page, next));
    }
}

/// <summary>Opaque keyset cursor over the cutoff and the id.</summary>
internal static class SnapshotCursor
{
    public static string Encode(DateTimeOffset cutoff, Guid id) =>
        Base64Url.EncodeToString(Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{cutoff.UtcTicks}:{id:N}")));

    public static bool TryDecode(string? value, out DateTimeOffset cutoff, out Guid id)
    {
        cutoff = default;
        id = default;
        if (string.IsNullOrEmpty(value) || value.Length > 96)
            return false;

        string[] parts;
        try
        {
            parts = Encoding.UTF8.GetString(Base64Url.DecodeFromChars(value)).Split(':');
        }
        catch (FormatException)
        {
            return false;
        }

        if (parts.Length != 2
            || !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
            || ticks > DateTimeOffset.MaxValue.Ticks
            || !Guid.TryParseExact(parts[1], "N", out id))
            return false;

        cutoff = new DateTimeOffset(ticks, TimeSpan.Zero);
        return true;
    }
}

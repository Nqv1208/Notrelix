using System.Buffers.Text;
using System.Globalization;
using System.Text;
using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Governance.Abstractions;

namespace Notrelix.Application.Features.Governance.AuditLog.Queries.ListAuditLog;

/// <summary>
/// The workspace audit log, newest first, as a bounded cursor page (default 50, max 200). Open to the workspace Owner and
/// Admin (ReadAudit); a Member is refused and that refusal is audited, a non-member gets the unknown-id answer. The first
/// read of an actor in a workspace within five minutes also writes one <c>AuditLogRead</c> row carrying the filters.
/// </summary>
public sealed record ListAuditLogQuery(
    Guid WorkspaceId,
    string? ResourceType = null,
    Guid? ResourceId = null,
    Guid? ActorUserId = null,
    string? Action = null,
    string? Outcome = null,
    string? Severity = null,
    DateTimeOffset? OccurredFrom = null,
    DateTimeOffset? OccurredTo = null,
    string? Cursor = null,
    int? Limit = null)
    : IQuery<Result<CursorPage<AuditLogEntryDto>>>, IAuthenticatedRequest, IWorkspaceRequest, IWriteRequest, IRequirePermission
{
    public const int DefaultLimit = 50;
    public const int MaxLimit = 200;

    /// <summary>The audit action of a read row. One row per (workspace, actor) per <see cref="ReadRowWindow"/>.</summary>
    public const string ReadAction = "AuditLogRead";
    public static readonly TimeSpan ReadRowWindow = TimeSpan.FromMinutes(5);

    public PermissionAction Permission => PermissionAction.ReadAudit;
    PermissionAction IRequirePermission.Action => Permission;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId, WorkspaceId);
    ResourceRef? IRequirePermission.Resource => Resource;
}

public sealed class ListAuditLogQueryHandler : IRequestHandler<ListAuditLogQuery, Result<CursorPage<AuditLogEntryDto>>>
{
    private readonly IAuditLogReader _reader;
    private readonly IAuditService _audit;
    private readonly ICurrentRequestContext _request;
    private readonly IDateTimeProvider _clock;

    public ListAuditLogQueryHandler(
        IAuditLogReader reader, IAuditService audit, ICurrentRequestContext request, IDateTimeProvider clock)
    {
        _reader = reader;
        _audit = audit;
        _request = request;
        _clock = clock;
    }

    public async Task<Result<CursorPage<AuditLogEntryDto>>> Handle(ListAuditLogQuery request, CancellationToken cancellationToken)
    {
        var limit = request.Limit ?? ListAuditLogQuery.DefaultLimit;
        AuditLogPosition? after = AuditLogCursor.TryDecode(request.Cursor, out var position) ? position : null;
        var filter = new AuditLogFilter(
            Text(request.ResourceType), request.ResourceId, request.ActorUserId, Text(request.Action),
            Text(request.Outcome), Text(request.Severity), request.OccurredFrom, request.OccurredTo);

        var rows = await _reader.ListAsync(request.WorkspaceId, filter, after, limit + 1, cancellationToken);
        var hasMore = rows.Count > limit;
        var page = rows.Take(limit).ToList();
        var nextCursor = hasMore ? AuditLogCursor.Encode(page[^1].OccurredAt, page[^1].Id) : null;

        var now = _clock.UtcNow;
        if (!await _reader.HasRowSinceAsync(request.WorkspaceId, _request.UserId, ListAuditLogQuery.ReadAction, now - ListAuditLogQuery.ReadRowWindow, cancellationToken))
        {
            // The filters are recorded, never the rows. Written on the request's session, so it commits with this read.
            await _audit.RecordAsync(
                request.WorkspaceId,
                _request.UserId,
                ListAuditLogQuery.ReadAction,
                ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), request.WorkspaceId, request.WorkspaceId),
                AuditMetadata.Create(),
                AuditSeverity.Info,
                cancellationToken: cancellationToken,
                change: new AuditChange(null, null, null, new
                {
                    resourceType = request.ResourceType,
                    resourceId = request.ResourceId,
                    actorUserId = request.ActorUserId,
                    action = request.Action,
                    outcome = request.Outcome,
                    severity = request.Severity,
                    occurredFrom = request.OccurredFrom,
                    occurredTo = request.OccurredTo,
                    limit,
                }));
        }

        return Result<CursorPage<AuditLogEntryDto>>.Success(new CursorPage<AuditLogEntryDto>(page, nextCursor));
    }

    private static string? Text(string? value) => string.IsNullOrEmpty(value) ? null : value;
}

public sealed class ListAuditLogQueryValidator : AbstractValidator<ListAuditLogQuery>
{
    public ListAuditLogQueryValidator()
    {
        RuleFor(x => x.Limit)
            .InclusiveBetween(1, ListAuditLogQuery.MaxLimit)
            .When(x => x.Limit.HasValue);
        RuleFor(x => x.Cursor)
            .Must(c => AuditLogCursor.TryDecode(c, out _))
            .When(x => !string.IsNullOrEmpty(x.Cursor))
            .WithMessage("Cursor is not a valid audit log cursor.");
        RuleFor(x => x.ResourceType)
            .Must(k => ResourceKind.TryCreate(k!, out _))
            .When(x => !string.IsNullOrEmpty(x.ResourceType))
            .WithMessage("'ResourceType' must be a canonical resource kind.");
        RuleFor(x => x.ResourceId)
            .NotEqual(Guid.Empty)
            .When(x => x.ResourceId.HasValue);
        RuleFor(x => x.ActorUserId)
            .NotEqual(Guid.Empty)
            .When(x => x.ActorUserId.HasValue);
        RuleFor(x => x.Action)
            .MaximumLength(160)
            .When(x => !string.IsNullOrEmpty(x.Action));
        RuleFor(x => x.Outcome)
            .MaximumLength(40)
            .When(x => !string.IsNullOrEmpty(x.Outcome));
        RuleFor(x => x.Severity)
            .Must(s => Enum.TryParse<AuditSeverity>(s, out _))
            .When(x => !string.IsNullOrEmpty(x.Severity))
            .WithMessage("'Severity' must be Info, Warning or Critical.");
        RuleFor(x => x)
            .Must(x => x.OccurredFrom is null || x.OccurredTo is null || x.OccurredFrom < x.OccurredTo)
            .WithMessage("'OccurredFrom' must be earlier than 'OccurredTo'.");
    }
}

/// <summary>Opaque keyset cursor over (occurred-at, id): base64url of <c>"&lt;utc-ticks&gt;:&lt;id-N&gt;"</c>.</summary>
internal static class AuditLogCursor
{
    public static string Encode(DateTimeOffset occurredAt, Guid id) =>
        Base64Url.EncodeToString(Encoding.UTF8.GetBytes(
            $"{occurredAt.UtcTicks.ToString(CultureInfo.InvariantCulture)}:{id:N}"));

    public static bool TryDecode(string? value, out AuditLogPosition position)
    {
        position = default;
        if (string.IsNullOrEmpty(value) || value.Length > 128)
            return false;

        string raw;
        try
        {
            raw = Encoding.UTF8.GetString(Base64Url.DecodeFromChars(value));
        }
        catch (FormatException)
        {
            return false;
        }

        var parts = raw.Split(':');
        if (parts.Length != 2
            || !Guid.TryParseExact(parts[1], "N", out var id)
            || !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
            || ticks < DateTimeOffset.MinValue.UtcTicks
            || ticks > DateTimeOffset.MaxValue.UtcTicks)
        {
            return false;
        }

        position = new AuditLogPosition(new DateTimeOffset(ticks, TimeSpan.Zero), id);
        return true;
    }
}

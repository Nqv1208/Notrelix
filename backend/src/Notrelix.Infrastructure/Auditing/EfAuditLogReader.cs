using Notrelix.Application.Features.Governance.Abstractions;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.Auditing;

/// <summary>
/// Reads <c>audit.audit_logs</c> through the request's data session, so the workspace read policy applies: a workspace
/// Owner or Admin reads the rows of the workspace, anyone else reads none. The workspace filter is applied here as well.
/// </summary>
public sealed class EfAuditLogReader : IAuditLogReader
{
    private readonly ApplicationDbContext _db;

    public EfAuditLogReader(ApplicationDbContext db)
    {
        _db = db;
    }

    public async Task<IReadOnlyList<AuditLogEntryDto>> ListAsync(
        Guid workspaceId,
        AuditLogFilter filter,
        AuditLogPosition? after,
        int take,
        CancellationToken cancellationToken)
    {
        var rows = _db.EnterpriseAuditLogs.AsNoTracking().Where(a => a.WorkspaceId == workspaceId);

        if (filter.ResourceType is { } resourceType)
            rows = rows.Where(a => a.ResourceKind == resourceType);
        if (filter.ResourceId is { } resourceId)
            rows = rows.Where(a => a.ResourceId == resourceId);
        if (filter.ActorUserId is { } actorUserId)
            rows = rows.Where(a => a.ActorUserId == actorUserId);
        if (filter.Action is { } action)
            rows = rows.Where(a => a.Action == action);
        if (filter.Outcome is { } outcome)
            rows = rows.Where(a => a.Outcome == outcome);
        if (filter.Severity is { } severity)
            rows = rows.Where(a => a.Severity == severity);
        if (filter.OccurredFrom is { } from)
            rows = rows.Where(a => a.OccurredAt >= from);
        if (filter.OccurredTo is { } to)
            rows = rows.Where(a => a.OccurredAt < to);

        if (after is { } position)
        {
            rows = rows.Where(a => a.OccurredAt < position.OccurredAt
                || (a.OccurredAt == position.OccurredAt && a.Id.CompareTo(position.Id) < 0));
        }

        var page = await rows
            .OrderByDescending(a => a.OccurredAt)
            .ThenByDescending(a => a.Id)
            .Take(take)
            .Select(a => new
            {
                a.Id,
                a.OccurredAt,
                a.ActorUserId,
                a.ActorType,
                a.Action,
                a.ResourceKind,
                a.ResourceId,
                a.SubjectType,
                a.SubjectId,
                a.Severity,
                a.Outcome,
                a.MetadataJson,
                a.BeforeJson,
                a.AfterJson,
            })
            .ToListAsync(cancellationToken);

        return page.Select(a => new AuditLogEntryDto(
            a.Id,
            a.OccurredAt,
            a.ActorUserId,
            a.ActorType,
            a.Action,
            a.ResourceKind,
            a.ResourceId,
            a.SubjectType,
            a.SubjectId,
            a.Severity,
            a.Outcome,
            a.MetadataJson.RootElement.Clone(),
            a.BeforeJson is null ? null : a.BeforeJson.RootElement.Clone(),
            a.AfterJson is null ? null : a.AfterJson.RootElement.Clone()))
            .ToList();
    }

    public Task<bool> HasRowSinceAsync(
        Guid workspaceId,
        Guid actorUserId,
        string action,
        DateTimeOffset since,
        CancellationToken cancellationToken)
    {
        return _db.EnterpriseAuditLogs.AsNoTracking().AnyAsync(a =>
            a.WorkspaceId == workspaceId
            && a.ActorUserId == actorUserId
            && a.Action == action
            && a.OccurredAt >= since,
            cancellationToken);
    }
}

using System.Text.Json;

namespace Notrelix.Application.Features.Governance.Abstractions;

/// <summary>
/// The optional filters of the workspace audit log. Every field is optional and they combine with AND.
/// <c>OccurredFrom</c> is inclusive and <c>OccurredTo</c> is exclusive.
/// </summary>
public sealed record AuditLogFilter(
    string? ResourceType,
    Guid? ResourceId,
    Guid? ActorUserId,
    string? Action,
    string? Outcome,
    string? Severity,
    DateTimeOffset? OccurredFrom,
    DateTimeOffset? OccurredTo);

/// <summary>Keyset position of an audit row in the newest-first ordering (occurred-at, then id).</summary>
public readonly record struct AuditLogPosition(DateTimeOffset OccurredAt, Guid Id);

/// <summary>
/// One audit row as a workspace administrator reads it. The actor is a user id, or none for a platform (System) change.
/// Client address and user agent are not part of this read model.
/// </summary>
public sealed record AuditLogEntryDto(
    Guid Id,
    DateTimeOffset OccurredAt,
    Guid? ActorUserId,
    string ActorType,
    string Action,
    string? ResourceType,
    Guid? ResourceId,
    string? SubjectType,
    Guid? SubjectId,
    string Severity,
    string Outcome,
    JsonElement Metadata,
    JsonElement? Before,
    JsonElement? After);

/// <summary>
/// Reads the audit rows of one workspace through the request's data session, so the row-level security policy of the
/// audit table applies to the reader's role. Every read is bounded to the workspace it is given.
/// </summary>
public interface IAuditLogReader
{
    Task<IReadOnlyList<AuditLogEntryDto>> ListAsync(
        Guid workspaceId,
        AuditLogFilter filter,
        AuditLogPosition? after,
        int take,
        CancellationToken cancellationToken);

    /// <summary>True when the actor already has a row with this action in the workspace at or after <paramref name="since"/>.</summary>
    Task<bool> HasRowSinceAsync(
        Guid workspaceId,
        Guid actorUserId,
        string action,
        DateTimeOffset since,
        CancellationToken cancellationToken);
}

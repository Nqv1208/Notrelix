using Notrelix.Application.Common.Exceptions;
using Notrelix.Application.Features.Identity.Operator;
using Notrelix.Application.Features.Identity.Security.Abstractions;
using Notrelix.Application.Features.Operators.Public.Audit;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.Operators;

/// <summary>
/// Reads identity security changes under the <c>notrelix_operator</c> login, which holds no privilege on
/// audit.security_events: the owner-defined function of 059_identity_security_events.sql is the whole door.
/// </summary>
internal sealed class OperatorIdentitySecurityEvents(ApplicationDbContext context, IOperatorAuditTrail audit, IOperatorChangeCommit commit)
    : IOperatorIdentitySecurityEvents
{
    // An audit entry needs a target; a read across all people has one fixed id.
    private static readonly Guid EveryoneId = new("00000000-0000-0000-0000-00000000a011");

    public async Task<IReadOnlyList<OperatorIdentitySecurityEventDto>> ListAsync(
        Guid? userId, string? kind, DateTimeOffset? before, Guid? beforeId, int take, CancellationToken cancellationToken)
    {
        if (kind is not null && !IdentitySecurityChanges.All.Contains(kind))
            throw new ValidationException([new FluentValidation.Results.ValidationFailure("kind", "Unknown kind.")]);

        // Stored before the rows are read, so nobody sees them without an entry.
        audit.Record(new OperatorAuditRecord(
            "identity.security-events.read", "identity-security-events", userId ?? EveryoneId, null,
            "Read identity security changes", null, new { userId, kind }));
        await commit.CommitAsync(cancellationToken);

        var eventType = kind is null ? null : IdentitySecurityChanges.EventTypePrefix + kind;
        var rows = await context.Database
            .SqlQuery<Row>($"SELECT id, user_id, actor_user_id, event_type, outcome, occurred_at, ip_address, user_agent, session_id FROM operators.identity_security_events({userId}::uuid, {eventType}::text, {before?.ToUniversalTime()}::timestamptz, {beforeId}::uuid, {take}::integer)")
            .ToListAsync(cancellationToken);

        return rows.Select(r => new OperatorIdentitySecurityEventDto(
                r.Id, r.UserId, r.ActorUserId, r.EventType[IdentitySecurityChanges.EventTypePrefix.Length..], r.Outcome,
                r.OccurredAt, r.IpAddress, r.UserAgent, r.SessionId))
            .OrderByDescending(r => r.OccurredAt).ThenByDescending(r => r.Id)
            .ToList();
    }

    private sealed class Row
    {
        public Guid Id { get; set; }
        public Guid UserId { get; set; }
        public Guid ActorUserId { get; set; }
        public string EventType { get; set; } = "";
        public string Outcome { get; set; } = "";
        public DateTimeOffset OccurredAt { get; set; }
        public string? IpAddress { get; set; }
        public string? UserAgent { get; set; }
        public Guid? SessionId { get; set; }
    }
}

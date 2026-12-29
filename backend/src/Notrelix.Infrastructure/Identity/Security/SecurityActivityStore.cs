using System.Text.Json;
using Notrelix.Application.Features.Identity.Security.Abstractions;
using Notrelix.Domain.Identity.Security;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Data.Audit;

namespace Notrelix.Infrastructure.Identity.Security;

/// <summary>
/// EF implementation of the security activity ports. Recording only stages the entry on the request
/// data session's context, so it commits (or rolls back) with the state change it describes. A change (not a sign-in)
/// also stages the operator's audit entry in <c>audit.security_events</c>: it belongs to the person, so it names no
/// account or workspace and no tenant login can read it.
/// Reading is always filtered by the owning user id.
/// </summary>
internal sealed class SecurityActivityStore : ISecurityActivityRecorder, ISecurityActivityReader
{
    private readonly ApplicationDbContext _context;
    private readonly IClientMetadata _client;
    private readonly ICurrentRequestContext _request;

    public SecurityActivityStore(ApplicationDbContext context, IClientMetadata client, ICurrentRequestContext request)
    {
        _context = context;
        _client = client;
        _request = request;
    }

    public void Record(Guid userId, SecurityActivityType type, DateTimeOffset occurredAt, Guid? sessionId = null)
    {
        _context.SecurityActivity.Add(SecurityActivityEntry.Record(
            userId, type, occurredAt, _client.IpAddress, _client.UserAgent, sessionId));

        if (IdentitySecurityChanges.All.Contains(type.ToString()))
            Audit(userId, type.ToString(), occurredAt, sessionId);
    }

    public void Audit(Guid userId, string change, DateTimeOffset occurredAt, Guid? sessionId = null)
    {
        // A signed-out step (reset link, sign-in enrolment) proved control of the person's own credential: they are the actor.
        var actorUserId = _request.IsAuthenticated ? _request.UserId : userId;
        _context.EnterpriseSecurityEvents.Add(new SecurityEvent(
            workspaceId: null,
            userId: userId,
            eventType: IdentitySecurityChanges.EventTypePrefix + change,
            severity: "Info",
            outcome: "Succeeded",
            riskScore: null,
            ipAddress: _client.IpAddress,
            userAgent: _client.UserAgent,
            deviceId: null,
            sessionId: sessionId,
            resourceType: null,
            resourceId: null,
            correlationId: null,
            metadataJson: JsonSerializer.SerializeToDocument(new { actorUserId }),
            occurredAt: occurredAt));
    }

    public async Task<IReadOnlyList<SecurityActivityDto>> ListAsync(
        Guid userId,
        SecurityActivityPosition? after,
        int take,
        CancellationToken cancellationToken)
    {
        var query = _context.SecurityActivity.AsNoTracking().Where(e => e.UserId == userId);

        if (after is { } position)
        {
            var at = position.OccurredAt;
            var id = position.Id;
            query = query.Where(e => e.OccurredAt < at || (e.OccurredAt == at && e.Id.CompareTo(id) < 0));
        }

        return await query
            .OrderByDescending(e => e.OccurredAt)
            .ThenByDescending(e => e.Id)
            .Take(take)
            .Select(e => new SecurityActivityDto(e.Id, e.Type, e.OccurredAt, e.IpAddress, e.UserAgent, e.SessionId))
            .ToListAsync(cancellationToken);
    }
}

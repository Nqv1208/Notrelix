using Notrelix.Application.Features.Integrations.Abstractions;
using Notrelix.Application.Features.Integrations.Calendar.DTOs;
using Notrelix.Application.Features.Integrations.Public.SyncOutcomes;

namespace Notrelix.Application.Features.Integrations.Connections.Services;

/// <summary>
/// Integrations-owned implementation of the sync outcomes Analytics reports: the listed connections, their active calendar
/// bindings, and one GROUP BY over the delivery log of those connections.
/// </summary>
public sealed class ConnectionSyncFactsService : IConnectionSyncFacts
{
    /// <summary>The words a calendar binding reports, worst first; they are words of <see cref="IntegrationSyncHealth"/>.</summary>
    private static readonly string[] CalendarHealthWorstFirst =
        [IntegrationSyncHealth.Failed, IntegrationSyncHealth.RateLimited, IntegrationSyncHealth.Syncing];

    private readonly IIntegrationDbContext _context;

    public ConnectionSyncFactsService(IIntegrationDbContext context) => _context = context;

    public async Task<IReadOnlyList<ConnectionSyncFact>> ListAsync(
        Guid workspaceId, DateTimeOffset since, DateTimeOffset now, Guid? connectionId, CancellationToken cancellationToken)
    {
        var listed = _context.IntegrationConnections.AsNoTracking()
            .Where(c => c.WorkspaceId == workspaceId && c.DeletedAt == null && c.Status != IntegrationConnectionStatus.Revoked);
        if (connectionId is { } only) listed = listed.Where(c => c.Id == only);
        var connections = await listed.OrderBy(c => c.CreatedAt).ThenBy(c => c.Id).ToListAsync(cancellationToken);
        if (connections.Count == 0) return [];

        var ids = connections.Select(c => c.Id).ToArray();
        var bindings = (await _context.CalendarIntegrations.AsNoTracking()
                .Where(b => b.WorkspaceId == workspaceId && b.DeletedAt == null && b.IsActive && ids.Contains(b.ConnectionId))
                .ToListAsync(cancellationToken))
            .ToLookup(b => b.ConnectionId);
        var finished = (await _context.OutboundDeliveryLog.AsNoTracking()
                .Where(d => d.WorkspaceId == workspaceId && ids.Contains(d.ConnectionId) && d.CreatedAt >= since
                    && (d.Status == OutboundDeliveryStatus.Sent || d.Status == OutboundDeliveryStatus.Failed))
                .GroupBy(d => new { d.ConnectionId, d.Status })
                .Select(g => new { g.Key.ConnectionId, g.Key.Status, Deliveries = g.Count() })
                .ToListAsync(cancellationToken))
            .ToLookup(d => d.ConnectionId);

        return connections.Select(c =>
        {
            var calendars = bindings[c.Id].ToList();
            // Only an outgoing provider writes the delivery log; for any other an empty log says nothing about its syncs.
            var counted = c.Provider is IntegrationProvider.Webhook or IntegrationProvider.Slack;
            return new ConnectionSyncFact(
                c.Id,
                IntegrationCatalog.KeyOf(c.Provider),
                HealthOf(c, calendars, now),
                counted ? finished[c.Id].Sum(d => d.Deliveries) : null,
                counted ? finished[c.Id].Where(d => d.Status == OutboundDeliveryStatus.Failed).Sum(d => d.Deliveries) : null,
                calendars.Select(b => b.LastSyncedAt).Append(c.LastSuccessAt).Max());
        }).ToList();
    }

    /// <summary>The health the connection screens show; an otherwise idle connection takes the worst state of its calendars.</summary>
    private static string HealthOf(IntegrationConnection connection, IReadOnlyList<CalendarIntegration> calendars, DateTimeOffset now)
    {
        var health = IntegrationSyncHealth.Of(connection);
        if (health != IntegrationSyncHealth.Idle || calendars.Count == 0) return health;
        var states = calendars.Select(b => CalendarIntegrationMapper.StatusOf(b, now)).ToHashSet();
        return CalendarHealthWorstFirst.FirstOrDefault(states.Contains) ?? IntegrationSyncHealth.Idle;
    }
}

using Notrelix.Application.Events.Integrations;
using Notrelix.Application.Features.Integrations.Public.Notices;
using Notrelix.Application.Features.Workspaces.Public.Members;
using Notrelix.Domain.Collaboration.Preferences;
using Notrelix.Infrastructure.Data.Abstractions;
using Notrelix.Infrastructure.Data.Notifications;

namespace Notrelix.Infrastructure.Messaging.Consumers.Collaboration;

/// <summary>
/// "A connection needs authorizing again" (UC-INT-I04): the workspace's Owner and Admin members and the person who
/// connected it are told once in-app per outage, with the connection as the target the Inbox links to. A grant ends
/// once (the connection leaves Expired only by being authorized again), so a retried refresh adds no second notice;
/// the key names the outage by the event that started it. The notice names the connection, never a token or scope.
/// </summary>
[OrderingNotApplicable("Each outage notifies each person once, keyed by the ending event and person; deliveries commute.")]
public sealed class IntegrationConnectionExpiredNoticeConsumer : IConsumer<IntegrationConnectionExpiredIntegrationEvent>
{
    private readonly INotificationDbContext _notifications;
    private readonly IIntegrationConnectionNoticeFacts _connections;
    private readonly IWorkspaceMemberFacts _members;

    public IntegrationConnectionExpiredNoticeConsumer(
        INotificationDbContext notifications, IIntegrationConnectionNoticeFacts connections, IWorkspaceMemberFacts members)
    {
        _notifications = notifications;
        _connections = connections;
        _members = members;
    }

    /// <summary>The people told: the admins and the connector owner, each once.</summary>
    public static IReadOnlyList<Guid> Audience(IEnumerable<Guid> administrators, Guid? connectedBy) =>
        administrators.Concat(connectedBy is { } owner ? [owner] : [])
            .Where(id => id != Guid.Empty)
            .Distinct()
            .ToList();

    public static string DeduplicationKey(Guid connectionId, Guid endingEventId, Guid userId) =>
        $"{NotificationTypes.IntegrationConnectionExpiredProducedType}:{connectionId:N}:{endingEventId:N}:{userId:N}";

    public async Task Consume(ConsumeContext<IntegrationConnectionExpiredIntegrationEvent> context)
    {
        var msg = context.Message;
        var ct = context.CancellationToken;
        if (msg.AccountId is not { } accountId || msg.WorkspaceId is not { } workspaceId || accountId == Guid.Empty || workspaceId == Guid.Empty) return;

        // A connection that was authorized again, revoked or deleted before this ran tells nobody.
        var connection = await _connections.FindExpiredAsync(workspaceId, msg.ConnectionId, ct);
        if (connection is null) return;

        var admins = await _members.ListActiveAdministratorIdsAsync(workspaceId, ct);
        var recipients = Audience(admins, connection.ConnectedBy);
        if (recipients.Count == 0) return;

        var keys = recipients.Select(id => DeduplicationKey(msg.ConnectionId, msg.EventId, id)).ToList();
        var existing = (await _notifications.NotificationItems
                .AsNoTracking()
                .Where(n => n.DeduplicationKey != null && keys.Contains(n.DeduplicationKey))
                .Select(n => n.DeduplicationKey!)
                .ToListAsync(ct))
            .ToHashSet(StringComparer.Ordinal);

        var preferenceType = NotificationTypes.FromProducedType(NotificationTypes.IntegrationConnectionExpiredProducedType)!;
        var sets = await _notifications.NotificationPreferenceSets
            .AsNoTracking()
            .Include(s => s.Entries)
            .Where(s => recipients.Contains(s.UserId))
            .ToListAsync(ct);

        var now = DateTimeOffset.UtcNow;
        var added = false;
        foreach (var userId in recipients)
        {
            var key = DeduplicationKey(msg.ConnectionId, msg.EventId, userId);
            if (existing.Contains(key)) continue;

            var set = sets.FirstOrDefault(s => s.UserId == userId);
            var enabled = set?.IsEnabled(preferenceType, NotificationChannels.InApp)
                ?? NotificationPreferenceDefaults.IsEnabled(preferenceType, NotificationChannels.InApp);
            if (!enabled) continue;

            var item = NotificationItemRecord.Create(
                accountId: accountId,
                workspaceId: workspaceId,
                sourceContext: "integrations",
                notificationType: NotificationTypes.IntegrationConnectionExpiredProducedType,
                severity: NotificationSeverity.Warning,
                title: "Connection needs authorizing again",
                createdAt: now,
                actorUserId: null,
                sourceEventId: msg.EventId,
                subjectType: "IntegrationConnection",
                subjectId: msg.ConnectionId,
                resourceType: NotificationTypes.IntegrationConnectionResourceKind,
                resourceId: msg.ConnectionId,
                body: connection.Label,
                deduplicationKey: key);
            _notifications.NotificationItems.Add(item);
            _notifications.NotificationRecipients.Add(NotificationRecipientRecord.Create(
                accountId: accountId,
                notificationId: item.Id,
                workspaceId: workspaceId,
                recipientUserId: userId,
                createdAt: now));
            added = true;
        }

        if (added) await _notifications.SaveChangesAsync(ct);
    }
}

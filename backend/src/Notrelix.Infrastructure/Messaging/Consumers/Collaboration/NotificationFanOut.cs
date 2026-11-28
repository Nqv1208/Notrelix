using Notrelix.Domain.Collaboration.Preferences;
using Notrelix.Infrastructure.Data.Abstractions;
using Notrelix.Infrastructure.Data.Notifications;

namespace Notrelix.Infrastructure.Messaging.Consumers.Collaboration;

/// <summary>
/// Writes one in-app notification per recipient about a resource (an Item or a Page): idempotent by
/// <c>{producedType}:{scope}:{user}</c>, silent for a person who muted the thread or turned the matching in-app
/// preference off. The caller has already kept only the people who may see the resource.
/// </summary>
public static class NotificationFanOut
{
    public static async Task WriteAsync(
        INotificationDbContext notifications,
        Guid accountId,
        Guid workspaceId,
        string resourceKind,
        string subjectType,
        Guid resourceId,
        Guid? actorUserId,
        Guid? sourceEventId,
        string deduplicationScope,
        string producedType,
        string title,
        string? body,
        IReadOnlyCollection<Guid> recipients,
        DateTimeOffset now,
        CancellationToken ct)
    {
        if (recipients.Count == 0) return;

        var prefix = $"{producedType}:{deduplicationScope}:";
        var keys = recipients.Select(id => prefix + id).ToList();
        var existing = (await notifications.NotificationItems
                .AsNoTracking()
                .Where(n => n.DeduplicationKey != null && keys.Contains(n.DeduplicationKey))
                .Select(n => n.DeduplicationKey!)
                .ToListAsync(ct))
            .ToHashSet(StringComparer.Ordinal);

        // A person who muted the thread hears nothing new from it.
        var mutedBy = (await notifications.NotificationThreadMutes
                .AsNoTracking()
                .Where(m => m.ResourceKind == resourceKind && m.ResourceId == resourceId && recipients.Contains(m.UserId))
                .Select(m => m.UserId)
                .ToListAsync(ct))
            .ToHashSet();

        var preferenceType = NotificationTypes.FromProducedType(producedType)!;
        var sets = await notifications.NotificationPreferenceSets
            .AsNoTracking()
            .Include(s => s.Entries)
            .Where(s => recipients.Contains(s.UserId))
            .ToListAsync(ct);

        var added = false;
        foreach (var userId in recipients.Distinct())
        {
            var key = prefix + userId;
            if (existing.Contains(key) || mutedBy.Contains(userId)) continue;

            var set = sets.FirstOrDefault(s => s.UserId == userId);
            var enabled = set?.IsEnabled(preferenceType, NotificationChannels.InApp)
                ?? NotificationPreferenceDefaults.IsEnabled(preferenceType, NotificationChannels.InApp);
            if (!enabled) continue;

            var item = NotificationItemRecord.Create(
                accountId: accountId,
                workspaceId: workspaceId,
                sourceContext: "collaboration",
                notificationType: producedType,
                severity: NotificationSeverity.Info,
                title: title,
                createdAt: now,
                actorUserId: actorUserId,
                sourceEventId: sourceEventId,
                subjectType: subjectType,
                subjectId: resourceId,
                resourceType: resourceKind,
                resourceId: resourceId,
                body: body,
                deduplicationKey: key);
            notifications.NotificationItems.Add(item);
            notifications.NotificationRecipients.Add(NotificationRecipientRecord.Create(
                accountId: accountId,
                notificationId: item.Id,
                workspaceId: workspaceId,
                recipientUserId: userId,
                createdAt: now));
            added = true;
        }

        if (added) await notifications.SaveChangesAsync(ct);
    }
}

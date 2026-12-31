using Notrelix.Application.Features.Collaboration.Public.Notifications;
using Notrelix.Domain.Collaboration.Preferences;
using Notrelix.Infrastructure.Data.Abstractions;
using Notrelix.Infrastructure.Data.Notifications;

namespace Notrelix.Infrastructure.CrossContext.Collaboration.Notifications;

/// <summary>Writes Billing's notices into the same Inbox rows, preference sets and deduplication index as every other.</summary>
public sealed class PostgresBillingNotificationIntents(INotificationDbContext notifications) : IBillingNotificationIntents
{
    public const string ResourceKind = "billing.account";

    public async Task AddAsync(
        BillingNotification notification, IReadOnlyCollection<Guid> recipientUserIds, CancellationToken cancellationToken)
    {
        var sets = await notifications.NotificationPreferenceSets
            .AsNoTracking()
            .Include(s => s.Entries)
            .Where(s => recipientUserIds.Contains(s.UserId))
            .ToListAsync(cancellationToken);
        var preferenceType = NotificationTypes.FromProducedType(notification.ProducedType)!;

        foreach (var userId in recipientUserIds)
        {
            var enabled = sets.FirstOrDefault(s => s.UserId == userId)?.IsEnabled(preferenceType, NotificationChannels.InApp)
                ?? NotificationPreferenceDefaults.IsEnabled(preferenceType, NotificationChannels.InApp);
            if (!enabled) continue;

            var item = NotificationItemRecord.Create(
                accountId: notification.AccountId,
                workspaceId: notification.WorkspaceId,
                sourceContext: "billing",
                notificationType: notification.ProducedType,
                severity: NotificationSeverity.Warning,
                title: notification.Title,
                createdAt: notification.At,
                subjectType: "Billing",
                subjectId: notification.SubjectId,
                resourceType: ResourceKind,
                resourceId: notification.AccountId,
                body: notification.Detail,
                deduplicationKey: $"{notification.ProducedType}:{notification.Key}:{userId:N}");
            notifications.NotificationItems.Add(item);
            notifications.NotificationRecipients.Add(NotificationRecipientRecord.Create(
                accountId: notification.AccountId,
                notificationId: item.Id,
                workspaceId: notification.WorkspaceId,
                recipientUserId: userId,
                createdAt: notification.At));
        }
    }
}

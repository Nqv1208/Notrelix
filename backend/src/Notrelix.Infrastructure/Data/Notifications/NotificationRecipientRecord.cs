using System.Text.Json;

namespace Notrelix.Infrastructure.Data.Notifications;

public sealed class NotificationRecipientRecord
{
    public Guid Id { get; private set; }
    public Guid AccountId { get; private set; }
    public Guid NotificationId { get; private set; }
    public Guid WorkspaceId { get; private set; }
    public Guid RecipientUserId { get; private set; }
    public string? RecipientEmail { get; private set; }
    public string? RecipientName { get; private set; }
    public JsonDocument DeliveryPolicyJson { get; private set; } = JsonDocument.Parse("{}");
    public RecipientStatus Status { get; private set; }
    public DateTimeOffset? SeenAt { get; private set; }
    public DateTimeOffset? ReadAt { get; private set; }
    public DateTimeOffset? ArchivedAt { get; private set; }
    public DateTimeOffset? DismissedAt { get; private set; }

    /// <summary>When the person finished with the entry; a done entry leaves the default inbox list.</summary>
    public DateTimeOffset? DoneAt { get; private set; }

    /// <summary>The entry is hidden until this time, then returns unread.</summary>
    public DateTimeOffset? SnoozedUntil { get; private set; }

    /// <summary>When the person replied on the thread of a mention, which ends "needs your reply".</summary>
    public DateTimeOffset? RepliedAt { get; private set; }

    /// <summary>
    /// When the notification email job (UC-COL-D13) settled this row: queued its email, or found that none goes (email off for the type,
    /// no address, already read, a type with no email). Null while it waits. Rows written before the job existed are stamped by the migration.
    /// </summary>
    public DateTimeOffset? EmailHandledAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? UpdatedAt { get; private set; }

    private NotificationRecipientRecord() { }

    public static NotificationRecipientRecord Create(
        Guid accountId,
        Guid notificationId,
        Guid workspaceId,
        Guid recipientUserId,
        DateTimeOffset createdAt,
        string? recipientEmail = null,
        string? recipientName = null,
        JsonDocument? deliveryPolicyJson = null)
    {
        return new NotificationRecipientRecord
        {
            Id = Guid.CreateVersion7(),
            AccountId = accountId,
            NotificationId = notificationId,
            WorkspaceId = workspaceId,
            RecipientUserId = recipientUserId,
            RecipientEmail = recipientEmail,
            RecipientName = recipientName,
            DeliveryPolicyJson = deliveryPolicyJson ?? JsonDocument.Parse("{}"),
            Status = RecipientStatus.Unread,
            CreatedAt = createdAt
        };
    }

    /// <summary>The notification email job settled this row (UC-COL-D13); once set it stays.</summary>
    public void MarkEmailHandled(DateTimeOffset handledAt) => EmailHandledAt ??= handledAt;

    public void MarkAsSeen(DateTimeOffset seenAt)
    {
        if (Status != RecipientStatus.Unread) return;
        Status = RecipientStatus.Seen;
        SeenAt = seenAt;
        UpdatedAt = seenAt;
    }

    public void MarkAsRead(DateTimeOffset readAt)
    {
        if (Status == RecipientStatus.Read || Status == RecipientStatus.Archived) return;
        Status = RecipientStatus.Read;
        ReadAt = readAt;
        SeenAt ??= readAt;
        UpdatedAt = readAt;
    }

    public void Archive(DateTimeOffset archivedAt)
    {
        if (Status == RecipientStatus.Archived) return;
        Status = RecipientStatus.Archived;
        ArchivedAt = archivedAt;
        UpdatedAt = archivedAt;
    }

    public void Dismiss(DateTimeOffset dismissedAt)
    {
        if (Status == RecipientStatus.Dismissed) return;
        Status = RecipientStatus.Dismissed;
        DismissedAt = dismissedAt;
        UpdatedAt = dismissedAt;
    }
}

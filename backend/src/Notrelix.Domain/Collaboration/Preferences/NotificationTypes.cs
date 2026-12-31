namespace Notrelix.Domain.Collaboration.Preferences;

/// <summary>
/// The stable vocabulary of notification types a person can set preferences for (accepted 2026-10-23).
/// The codes are persisted and public: never rename or reuse one. Mention, Assigned and Watching have a
/// producer today; the others are reserved so a person can already choose, and each gains delivery when its
/// producer exists.
/// </summary>
public static class NotificationTypes
{
    public const string Assigned = "assigned";
    public const string Mention = "mention";
    public const string Approval = "approval";
    public const string Overdue = "overdue";
    public const string Watching = "watching";
    public const string Invitation = "invitation";
    public const string Digest = "digest";

    /// <summary>The types in the order a client shows them.</summary>
    public static readonly IReadOnlyList<string> All =
        [Assigned, Mention, Approval, Overdue, Watching, Invitation, Digest];

    public static bool IsKnown(string? type) => type is not null && All.Contains(type, StringComparer.Ordinal);

    /// <summary>
    /// The notification type literal a producer stamps on a stored notification for a mention
    /// (<c>NotificationItemRecord.NotificationType</c>); it maps to <see cref="Mention"/>.
    /// </summary>
    public const string MentionProducedType = "mention.created";

    /// <summary>The Item the person is assigned to; maps to <see cref="Assigned"/>.</summary>
    public const string ItemAssignedProducedType = "work.item.assigned";

    /// <summary>Someone else was assigned to an Item the person follows; maps to <see cref="Watching"/>.</summary>
    public const string ItemAssigneeAddedProducedType = "work.item.assignee-added";

    /// <summary>An Item the person follows changed status; maps to <see cref="Watching"/>.</summary>
    public const string ItemStatusChangedProducedType = "work.item.status-changed";

    /// <summary>An Item the person follows got a comment; maps to <see cref="Watching"/>.</summary>
    public const string ItemCommentedProducedType = "work.item.commented";

    /// <summary>Someone answered a comment thread the person wrote in (UC-COL-D11, L8); maps to <see cref="Watching"/>.</summary>
    public const string CommentRepliedProducedType = "collaboration.comment.replied";

    /// <summary>A Page the person follows got a comment (UC-COL-D12); maps to <see cref="Watching"/>.</summary>
    public const string PageCommentedProducedType = "documents.page.commented";

    /// <summary>A message an Automation rule sent to a member about an Item; maps to <see cref="Assigned"/>.</summary>
    public const string AutomationProducedType = "work.item.automation";

    /// <summary>An Item assigned to the person is due tomorrow (daily job); maps to <see cref="Overdue"/>.</summary>
    public const string ItemDueTomorrowProducedType = "work.item.due-tomorrow";

    /// <summary>An Item assigned to the person became overdue (daily job); maps to <see cref="Overdue"/>.</summary>
    public const string ItemOverdueProducedType = "work.item.overdue";

    /// <summary>The reminder the Item's own setting asked for, a set time before its due time; maps to <see cref="Overdue"/>.</summary>
    public const string ItemDueReminderProducedType = "work.item.due-reminder";

    /// <summary>Someone who waits on the person's work on an Item asked for an update; maps to <see cref="Assigned"/>.</summary>
    public const string ItemReminderProducedType = "work.item.reminder";

    /// <summary>The person is asked to approve or reject something; maps to <see cref="Approval"/>.</summary>
    public const string ApprovalRequestedProducedType = "approval.requested";

    /// <summary>An approval the person asked for was approved; maps to <see cref="Approval"/>.</summary>
    public const string ApprovalApprovedProducedType = "approval.approved";

    /// <summary>An approval the person asked for was rejected; maps to <see cref="Approval"/>.</summary>
    public const string ApprovalRejectedProducedType = "approval.rejected";

    /// <summary>A file the person asked a board to export is ready to download; maps to <see cref="Assigned"/>.</summary>
    public const string ExportReadyProducedType = "work.export.ready";

    /// <summary>
    /// Someone answered a form the person manages (D78.2); maps to <see cref="Assigned"/>, the "work for me"
    /// type, until the owner names a type of its own.
    /// </summary>
    public const string FormSubmissionCreatedProducedType = "work.form.submission-created";

    /// <summary>A connection's grant ended and needs authorizing again (UC-INT-I04); maps to <see cref="Assigned"/>, the "work for me" type.</summary>
    public const string IntegrationConnectionExpiredProducedType = "integrations.connection.expired";

    /// <summary>The resource kind of a connection notice: the Integrations connection.</summary>
    public const string IntegrationConnectionResourceKind = "integrations.connection";

    /// <summary>A billing manager's plan payment failed and is still unpaid; maps to <see cref="Assigned"/>.</summary>
    public const string BillingPaymentOverdueProducedType = "billing.payment.overdue";

    /// <summary>The account's trial ends within days; maps to <see cref="Assigned"/>.</summary>
    public const string BillingTrialEndingProducedType = "billing.trial.ending";

    /// <summary>The card on file expires, has expired or was declined; maps to <see cref="Assigned"/>.</summary>
    public const string BillingCardAttentionProducedType = "billing.card.attention";

    /// <summary>A person was mentioned in a chat message; maps to <see cref="Mention"/>.</summary>
    public const string ChatMentionProducedType = "chat.mention";

    /// <summary>A direct or group conversation received a message; maps to <see cref="Mention"/>, the "someone wrote to me" type.</summary>
    public const string ChatDirectMessageProducedType = "chat.direct-message";

    /// <summary>A reply arrived in a chat thread the person follows; maps to <see cref="Watching"/>.</summary>
    public const string ChatThreadReplyProducedType = "chat.thread-reply";

    /// <summary>A chat message carried an @channel broadcast; maps to <see cref="Mention"/>.</summary>
    public const string ChatBroadcastProducedType = "chat.broadcast";

    /// <summary>A moderator removed the person's chat message (UC-CHT-H03); maps to <see cref="Mention"/>.</summary>
    public const string ChatMessageRemovedProducedType = "chat.message-removed";

    /// <summary>The resource kind of a chat notification: the space the message was sent in.</summary>
    public const string ChatSpaceResourceKind = "chat.space";

    /// <summary>
    /// Maps the type literal a producer stores on a notification to the preference type, or null when the
    /// literal has no preference type.
    /// </summary>
    public static string? FromProducedType(string? producedType) => producedType switch
    {
        MentionProducedType or ChatMentionProducedType or ChatDirectMessageProducedType or ChatBroadcastProducedType or ChatMessageRemovedProducedType => Mention,
        ChatThreadReplyProducedType => Watching,
        ItemAssignedProducedType or AutomationProducedType or ItemReminderProducedType or ExportReadyProducedType
            or FormSubmissionCreatedProducedType
        or IntegrationConnectionExpiredProducedType
        or BillingPaymentOverdueProducedType or BillingTrialEndingProducedType or BillingCardAttentionProducedType => Assigned,
        ItemDueTomorrowProducedType or ItemOverdueProducedType or ItemDueReminderProducedType => Overdue,
        ApprovalRequestedProducedType or ApprovalApprovedProducedType or ApprovalRejectedProducedType => Approval,
        ItemAssigneeAddedProducedType or ItemStatusChangedProducedType or ItemCommentedProducedType
            or CommentRepliedProducedType or PageCommentedProducedType => Watching,
        _ => null,
    };
}

/// <summary>
/// The stable channel codes of the preference matrix. Mobile and quiet hours are later decisions.
/// </summary>
public static class NotificationChannels
{
    public const string InApp = "in_app";
    public const string Email = "email";

    public static readonly IReadOnlyList<string> All = [InApp, Email];

    public static bool IsKnown(string? channel) => channel is not null && All.Contains(channel, StringComparer.Ordinal);
}

/// <summary>One requested cell of the matrix: set <paramref name="Type"/> on <paramref name="Channel"/> to <paramref name="Enabled"/>.</summary>
public readonly record struct NotificationPreferenceChange(string Type, string Channel, bool Enabled);

/// <summary>
/// The value of a cell nobody has changed (accepted 2026-10-23): in-app is on for every type; email is on
/// for assigned, mention, approval and invitation and off for overdue, watching and digest.
/// </summary>
public static class NotificationPreferenceDefaults
{
    public static bool IsEnabled(string type, string channel)
    {
        if (!NotificationTypes.IsKnown(type) || !NotificationChannels.IsKnown(channel))
            return false;

        if (channel == NotificationChannels.InApp)
            return true;

        return type is NotificationTypes.Assigned or NotificationTypes.Mention
            or NotificationTypes.Approval or NotificationTypes.Invitation;
    }
}

namespace Notrelix.Domain.Collaboration;

/// <summary>
/// Rule codes for the Collaboration bounded context.
/// </summary>
public static class CollaborationRuleCodes
{
    // ── Notification ──────────────────────────────────────────────────────
    public const string Collaboration_Notification_CannotNotifySelf = "Collaboration_Notification_CannotNotifySelf";

    // ── Notification preferences ──────────────────────────────────────────
    public const string Collaboration_NotificationPreference_UnknownType = "Collaboration_NotificationPreference_UnknownType";
    public const string Collaboration_NotificationPreference_UnknownChannel = "Collaboration_NotificationPreference_UnknownChannel";
    public const string Collaboration_NotificationPreference_ConflictingChange = "Collaboration_NotificationPreference_ConflictingChange";
    public const string Collaboration_NotificationPreference_InvalidPause = "Collaboration_NotificationPreference_InvalidPause";
    public const string Collaboration_NotificationPreference_InvalidQuietHours = "Collaboration_NotificationPreference_InvalidQuietHours";
    public const string Collaboration_NotificationPreference_NoChanges = "Collaboration_NotificationPreference_NoChanges";

    // ── Reaction ──────────────────────────────────────────────────────────
    public const string Collaboration_Reaction_DuplicateReaction = "Collaboration_Reaction_DuplicateReaction";

    // ── Comment ───────────────────────────────────────────────────────────
    public const string Collaboration_Comment_ParentNotFound = "Collaboration_Comment_ParentNotFound";
    public const string Collaboration_Comment_ParentMustBeInSameTarget = "Collaboration_Comment_ParentMustBeInSameTarget";
    public const string Collaboration_Comment_ParentScopeMismatch = "Collaboration_Comment_ParentScopeMismatch";
    public const string Collaboration_Comment_CannotReplyToDeleted = "Collaboration_Comment_CannotReplyToDeleted";
    public const string Collaboration_Comment_AnchorInvalid = "Collaboration_Comment_AnchorInvalid";

    // ── Attachment ────────────────────────────────────────────────────────
    public const string Collaboration_Attachment_FileSizeMustBePositive = "Collaboration_Attachment_FileSizeMustBePositive";
    public const string Collaboration_Attachment_MaxAttachmentsExceeded = "Collaboration_Attachment_MaxAttachmentsExceeded";
    public const string Collaboration_Attachment_FileSizeExceeded = "Collaboration_Attachment_FileSizeExceeded";
    public const string Collaboration_Attachment_UploadAlreadyCommitted = "Collaboration_Attachment_UploadAlreadyCommitted";
    public const string Collaboration_Attachment_ObjectPurged = "Collaboration_Attachment_ObjectPurged";

    // ── Target ────────────────────────────────────────────────────────────
    public const string Collaboration_Target_Archived = "Collaboration_Target_Archived";
}

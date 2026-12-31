namespace Notrelix.Infrastructure.Messaging;

public static class ConsumerRegistrySetup
{
    public static IReadOnlyList<ConsumerDefinition> GetConsumerDefinitions()
    {
        return
        [
            new ConsumerDefinition
            {
                ConsumerName = "IntegrationConnectionRevokedConsumer",
                EventName = "integrations.integration-connection-revoked",
                EventVersion = 1,
                EndpointName = "notrelix-integrations-connection-revoked-v1",
                BoundedContext = "Integrations",
                Description = "Cleans up physical secrets after a connection is revoked",
                Maturity = ConsumerMaturity.Implemented
            },
            // ── Identity (5) ─────────────────────────────────────────────
            new ConsumerDefinition
            {
                ConsumerName = "IntegrationConnectionRealtimeConsumer",
                EventName = "integrations.integration-connection-changed",
                EventVersion = 1,
                EndpointName = "notrelix-integrations-connection-realtime-v1",
                BoundedContext = "Integrations",
                Description = "Tells the open Integrations page of each Owner and Admin to read again (notify-only frame on the per-user stream)",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "UserRegisteredConsumer",
                EventName = "identity.user-registered",
                EventVersion = 2,
                EndpointName = "notrelix-identity-user-registered-v1",
                BoundedContext = "Identity",
                Description = "Handles user registration",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "WorkspaceProvisioningConsumer",
                EventName = "identity.registration-completed",
                EventVersion = 1,
                EndpointName = "notrelix-identity-registration-completed-v1",
                BoundedContext = "Identity",
                Description = "Provisions workspace after registration",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "SendWelcomeEmailConsumer",
                EventName = "identity.registration-completed",
                EventVersion = 1,
                EndpointName = "notrelix-identity-send-welcome-email-v1",
                BoundedContext = "Identity",
                Description = "Sends welcome email after registration",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "SendEmailVerificationEmailConsumer",
                EventName = "identity.email-verification-delivery-requested",
                EventVersion = 1,
                EndpointName = "notrelix-identity-email-verification-v1",
                BoundedContext = "Identity",
                Description = "Sends email verification link",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "SendSecurityNoticeEmailConsumer",
                EventName = "identity.security-notice-requested",
                EventVersion = 1,
                EndpointName = "notrelix-identity-security-notice-v1",
                BoundedContext = "Identity",
                Description = "Tells the owner of an account that its sign-in security changed",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "SendRegistrationNoticeEmailConsumer",
                EventName = "identity.registration-attempted-on-existing-account",
                EventVersion = 1,
                EndpointName = "notrelix-identity-registration-notice-v1",
                BoundedContext = "Identity",
                Description = "Tells the owner of an existing address that someone tried to register with it",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "UserDeactivatedConsumer",
                EventName = "user.deactivated",
                EventVersion = 1,
                EndpointName = "notrelix-identity-user-deactivated-v1",
                BoundedContext = "Identity",
                Description = "Handles user deactivation",
                Maturity = ConsumerMaturity.Implemented
            },

            // ── Workspaces (4) ───────────────────────────────────────────
            new ConsumerDefinition
            {
                ConsumerName = "WorkspaceCreatedConsumer",
                EventName = "workspace.created",
                EventVersion = 1,
                EndpointName = "notrelix-workspace-created-v1",
                BoundedContext = "Workspaces",
                Description = "Handles workspace creation",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "AttachmentAddedUsageConsumer",
                EventName = "attachment.added",
                EventVersion = 1,
                EndpointName = "notrelix-analytics-usage-attachment-added-v1",
                BoundedContext = "Analytics",
                Description = "Adds one to the daily attachment count and the attachment feature usage of the workspace",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "WorkspaceMemberAddedConsumer",
                EventName = "workspace.member.added",
                EventVersion = 1,
                EndpointName = "notrelix-workspace-member-added-v1",
                BoundedContext = "Workspaces",
                Description = "Handles workspace member addition",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "WorkspaceMemberRemovedConsumer",
                EventName = "workspace.member.removed",
                EventVersion = 1,
                EndpointName = "notrelix-workspace-member-removed-v1",
                BoundedContext = "Workspaces",
                Description = "Handles workspace member removal",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "SendInvitationEmailConsumer",
                EventName = "workspaces.invitation-delivery-requested",
                EventVersion = 1,
                EndpointName = "notrelix-workspaces-invitation-delivery-v1",
                BoundedContext = "Workspaces",
                Description = "Sends workspace invitation email",
                Maturity = ConsumerMaturity.Implemented
            },

            // ── WorkManagement (3) ───────────────────────────────────────
            new ConsumerDefinition
            {
                ConsumerName = "BoardCreatedConsumer",
                EventName = "board.created",
                EventVersion = 1,
                EndpointName = "notrelix-work-board-created-v1",
                BoundedContext = "WorkManagement",
                Description = "Handles board creation",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "BoardItemCreatedConsumer",
                EventName = "board.item.created",
                EventVersion = 2,
                EndpointName = "notrelix-work-board-item-created-v2",
                BoundedContext = "WorkManagement",
                Description = "Handles board item creation",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "BoardItemFieldValueChangedConsumer",
                EventName = "board.item.field_value.changed",
                EventVersion = 1,
                EndpointName = "notrelix-work-board-item-field-value-changed-v1",
                BoundedContext = "WorkManagement",
                Description = "Handles board item field value changes",
                Maturity = ConsumerMaturity.Implemented
            },

            // ── Collaboration / Activity (4) ─────────────────────────────
            new ConsumerDefinition
            {
                ConsumerName = "BoardCreatedActivityConsumer",
                EventName = "board.created",
                EventVersion = 1,
                EndpointName = "notrelix-activity-board-created-v1",
                BoundedContext = "Collaboration",
                Description = "Records activity for board creation",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "CommentCreatedActivityConsumer",
                EventName = "comment.created",
                EventVersion = 1,
                EndpointName = "notrelix-activity-comment-created-v1",
                BoundedContext = "Collaboration",
                Description = "Records activity for comment creation",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "MentionCreatedActivityConsumer",
                EventName = "mention.created",
                EventVersion = 1,
                EndpointName = "notrelix-activity-mention-created-v1",
                BoundedContext = "Collaboration",
                Description = "Records activity for mention creation",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "WorkspaceMemberAddedActivityConsumer",
                EventName = "workspace.member.added",
                EventVersion = 1,
                EndpointName = "notrelix-activity-member-added-v1",
                BoundedContext = "Collaboration",
                Description = "Records activity for member addition",
                Maturity = ConsumerMaturity.Implemented
            },

            new ConsumerDefinition
            {
                ConsumerName = "PageCreatedActivityConsumer",
                EventName = "page.created",
                EventVersion = 1,
                EndpointName = "notrelix-activity-page-created-v1",
                BoundedContext = "Collaboration",
                Description = "Records the page activity row for a page being created",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "PageCommentedActivityConsumer",
                EventName = "comment.created",
                EventVersion = 1,
                EndpointName = "notrelix-activity-page-commented-v1",
                BoundedContext = "Collaboration",
                Description = "Records the page activity row for a comment on a page",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "PageCommentResolvedActivityConsumer",
                EventName = "comment.resolved",
                EventVersion = 1,
                EndpointName = "notrelix-activity-page-comment-resolved-v1",
                BoundedContext = "Collaboration",
                Description = "Records the page activity row for a page comment being resolved",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "PageRenamedActivityConsumer",
                EventName = "page.renamed",
                EventVersion = 1,
                EndpointName = "notrelix-activity-page-renamed-v1",
                BoundedContext = "Collaboration",
                Description = "Records the page activity row for a page being renamed",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "PageMovedActivityConsumer",
                EventName = "page.moved",
                EventVersion = 1,
                EndpointName = "notrelix-activity-page-moved-v1",
                BoundedContext = "Collaboration",
                Description = "Records the page activity row for a page being moved",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "PageTrashedActivityConsumer",
                EventName = "page.archived",
                EventVersion = 1,
                EndpointName = "notrelix-activity-page-trashed-v1",
                BoundedContext = "Collaboration",
                Description = "Records the page activity row for a page going to the trash",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "PageRestoredActivityConsumer",
                EventName = "page.restored",
                EventVersion = 1,
                EndpointName = "notrelix-activity-page-restored-v1",
                BoundedContext = "Collaboration",
                Description = "Records the page activity row for a page being restored",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "ItemCreatedActivityConsumer",
                EventName = "board.item.created",
                EventVersion = 2,
                EndpointName = "notrelix-activity-item-created-v1",
                BoundedContext = "Collaboration",
                Description = "Records the history row for an Item being created",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "ItemRenamedActivityConsumer",
                EventName = "board_item.renamed",
                EventVersion = 1,
                EndpointName = "notrelix-activity-item-renamed-v1",
                BoundedContext = "Collaboration",
                Description = "Records the history row for an Item being renamed",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "ItemFieldChangedActivityConsumer",
                EventName = "board.item.field_value.changed",
                EventVersion = 1,
                EndpointName = "notrelix-activity-item-field-changed-v1",
                BoundedContext = "Collaboration",
                Description = "Records the history row for a status or field value change",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "ItemMovedActivityConsumer",
                EventName = "board_item.moved",
                EventVersion = 2,
                EndpointName = "notrelix-activity-item-moved-v1",
                BoundedContext = "Collaboration",
                Description = "Records the history row for an Item moving to another group",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "ItemDatesChangedActivityConsumer",
                EventName = "work-management.board-item-dates-changed",
                EventVersion = 1,
                EndpointName = "notrelix-activity-item-dates-changed-v1",
                BoundedContext = "Collaboration",
                Description = "Records the history row for an Item's dates changing",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "ItemMovedToBoardActivityConsumer",
                EventName = "work-management.board-item-moved-to-board",
                EventVersion = 1,
                EndpointName = "notrelix-activity-item-moved-to-board-v1",
                BoundedContext = "Collaboration",
                Description = "Records the history row for an Item moving to another Board",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "ItemAssignedActivityConsumer",
                EventName = "work-management.board-item-member-assigned",
                EventVersion = 1,
                EndpointName = "notrelix-activity-item-assigned-v1",
                BoundedContext = "Collaboration",
                Description = "Records the history row for a person being assigned",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "ItemUnassignedActivityConsumer",
                EventName = "work-management.board-item-member-unassigned",
                EventVersion = 1,
                EndpointName = "notrelix-activity-item-unassigned-v1",
                BoundedContext = "Collaboration",
                Description = "Records the history row for a person being taken off an Item",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "ItemLabelAddedActivityConsumer",
                EventName = "work-management.board-item-label-added",
                EventVersion = 1,
                EndpointName = "notrelix-activity-item-label-added-v1",
                BoundedContext = "Collaboration",
                Description = "Records the history row for a label being put on an Item",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "ItemLabelRemovedActivityConsumer",
                EventName = "work-management.board-item-label-removed",
                EventVersion = 1,
                EndpointName = "notrelix-activity-item-label-removed-v1",
                BoundedContext = "Collaboration",
                Description = "Records the history row for a label being taken off an Item",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "ItemChecklistAddedActivityConsumer",
                EventName = "work-management.board-item-checklist-added",
                EventVersion = 1,
                EndpointName = "notrelix-activity-item-checklist-added-v1",
                BoundedContext = "Collaboration",
                Description = "Records the history row for a checklist being added to an Item",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "ItemChecklistRenamedActivityConsumer",
                EventName = "work-management.board-item-checklist-renamed",
                EventVersion = 1,
                EndpointName = "notrelix-activity-item-checklist-renamed-v1",
                BoundedContext = "Collaboration",
                Description = "Records the history row for a checklist being renamed",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "ItemChecklistDeletedActivityConsumer",
                EventName = "work-management.board-item-checklist-deleted",
                EventVersion = 1,
                EndpointName = "notrelix-activity-item-checklist-deleted-v1",
                BoundedContext = "Collaboration",
                Description = "Records the history row for a checklist being deleted",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "ItemChecklistItemAddedActivityConsumer",
                EventName = "work-management.board-item-checklist-item-added",
                EventVersion = 1,
                EndpointName = "notrelix-activity-item-checklist-item-added-v1",
                BoundedContext = "Collaboration",
                Description = "Records the history row for a to-do being added to a checklist",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "ItemChecklistItemCompletedActivityConsumer",
                EventName = "work-management.board-item-checklist-item-completion-changed",
                EventVersion = 1,
                EndpointName = "notrelix-activity-item-checklist-item-completion-changed-v1",
                BoundedContext = "Collaboration",
                Description = "Records the history row for a to-do being ticked or unticked",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "ItemChecklistItemRemovedActivityConsumer",
                EventName = "work-management.board-item-checklist-item-removed",
                EventVersion = 1,
                EndpointName = "notrelix-activity-item-checklist-item-removed-v1",
                BoundedContext = "Collaboration",
                Description = "Records the history row for a to-do being removed from a checklist",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "ItemArchivedActivityConsumer",
                EventName = "board_item.archived",
                EventVersion = 2,
                EndpointName = "notrelix-activity-item-archived-v1",
                BoundedContext = "Collaboration",
                Description = "Records the history row for an Item being archived",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "ItemUnarchivedActivityConsumer",
                EventName = "work-management.board-item-unarchived",
                EventVersion = 1,
                EndpointName = "notrelix-activity-item-unarchived-v1",
                BoundedContext = "Collaboration",
                Description = "Records the history row for an Item leaving the archive",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "ItemDeletedActivityConsumer",
                EventName = "work-management.board-item-deleted",
                EventVersion = 1,
                EndpointName = "notrelix-activity-item-deleted-v1",
                BoundedContext = "Collaboration",
                Description = "Records the history row for an Item being deleted",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "ItemRestoredActivityConsumer",
                EventName = "work-management.board-item-restored",
                EventVersion = 1,
                EndpointName = "notrelix-activity-item-restored-v1",
                BoundedContext = "Collaboration",
                Description = "Records the history row for a deleted Item being restored",
                Maturity = ConsumerMaturity.Implemented
            },

            new ConsumerDefinition
            {
                ConsumerName = "PageBlocksSavedMentionConsumer",
                EventName = "page.blocks-saved",
                EventVersion = 1,
                EndpointName = "notrelix-collab-page-blocks-saved-mention-v1",
                BoundedContext = "Collaboration",
                Description = "Records a mention for each person a saved page edit newly mentions",
                Maturity = ConsumerMaturity.Implemented
            },

            // ── Collaboration / Notifications (1) ────────────────────────
            new ConsumerDefinition
            {
                ConsumerName = "MentionCreatedNotificationConsumer",
                EventName = "mention.created",
                EventVersion = 1,
                EndpointName = "notrelix-notification-mention-created-v1",
                BoundedContext = "Collaboration",
                Description = "Sends notification for mention creation",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "BoardItemCreatedFollowConsumer",
                EventName = "board.item.created",
                EventVersion = 2,
                EndpointName = "notrelix-collab-item-created-follow-v1",
                BoundedContext = "Collaboration",
                Description = "Follows a created Item for its creator",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "BoardItemMemberAssignedFollowConsumer",
                EventName = "work-management.board-item-member-assigned",
                EventVersion = 1,
                EndpointName = "notrelix-collab-item-assigned-follow-v1",
                BoundedContext = "Collaboration",
                Description = "Follows an assigned Item for its assignee and notifies followers",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "BoardItemOwnersRemindedNotificationConsumer",
                EventName = "work-management.board-item-owners-reminded",
                EventVersion = 1,
                EndpointName = "notrelix-collab-item-owners-reminded-notification-v1",
                BoundedContext = "Collaboration",
                Description = "Tells each person in charge of an Item that someone waits on them",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "BoardItemStatusChangedFollowConsumer",
                EventName = "board.item.field_value.changed",
                EventVersion = 1,
                EndpointName = "notrelix-collab-item-status-follow-v1",
                BoundedContext = "Collaboration",
                Description = "Notifies followers of an Item status change",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "CommentCreatedFollowConsumer",
                EventName = "comment.created",
                EventVersion = 1,
                EndpointName = "notrelix-collab-comment-follow-v1",
                BoundedContext = "Collaboration",
                Description = "Notifies followers of a comment on an Item",
                Maturity = ConsumerMaturity.Implemented
            },

            new ConsumerDefinition
            {
                ConsumerName = "ApprovalRequestedNotificationConsumer",
                EventName = "work-management.approval-requested",
                EventVersion = 1,
                EndpointName = "notrelix-collab-approval-requested-notification-v1",
                BoundedContext = "Collaboration",
                Description = "Tells an approver they were asked to decide an approval request",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "ApprovalTeamRequestedNotificationConsumer",
                EventName = "work-management.approval-team-requested",
                EventVersion = 1,
                EndpointName = "notrelix-collab-approval-team-requested-notification-v1",
                BoundedContext = "Collaboration",
                Description = "Tells the current members of an approver Team they were asked to decide an approval request",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "ApprovalDecidedNotificationConsumer",
                EventName = "work-management.approval-decided",
                EventVersion = 1,
                EndpointName = "notrelix-collab-approval-decided-notification-v1",
                BoundedContext = "Collaboration",
                Description = "Tells a requester their approval request was decided",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "FormSubmissionNotificationConsumer",
                EventName = "work-management.form-submission-created",
                EventVersion = 1,
                EndpointName = "notrelix-collab-form-submission-notification-v1",
                BoundedContext = "Collaboration",
                Description = "Tells the people who manage a form that it got a new response",
                Maturity = ConsumerMaturity.Implemented
            },

            new ConsumerDefinition
            {
                ConsumerName = "IntegrationConnectionExpiredNoticeConsumer",
                EventName = "integrations.integration-connection-expired",
                EventVersion = 1,
                EndpointName = "notrelix-collab-connection-expired-notice-v1",
                BoundedContext = "Collaboration",
                Description = "Tells the workspace admins and the connector owner once that a connection needs authorizing again",
                Maturity = ConsumerMaturity.Implemented
            },

            // ── Billing (2) ──────────────────────────────────────────────
            new ConsumerDefinition
            {
                ConsumerName = "AutomationRunUsageConsumer",
                EventName = "automation.execution-succeeded",
                EventVersion = 1,
                EndpointName = "notrelix-billing-automation-run-usage-v1",
                BoundedContext = "Billing",
                Description = "Counts one metered run for each successful automation execution",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "SubscriptionChangedConsumer",
                EventName = "subscription.changed",
                EventVersion = 1,
                EndpointName = "notrelix-billing-subscription-changed-v1",
                BoundedContext = "Billing",
                Description = "Handles subscription change",
                Maturity = ConsumerMaturity.Implemented
            },

            // ══════════════════════════════════════════════════════════════
            // ── Stub consumers (26) ──────────────────────────────────────
            // ══════════════════════════════════════════════════════════════

            // Accounts
            new ConsumerDefinition
            {
                ConsumerName = "AccountCreated",
                EventName = "account.created",
                EventVersion = 1,
                EndpointName = "notrelix-account-created-v1",
                BoundedContext = "Accounts",
                Description = "Account created",
                Maturity = ConsumerMaturity.Stub
            },

            // Workspaces (stubs)
            new ConsumerDefinition
            {
                ConsumerName = "WorkspaceArchived",
                EventName = "workspace.archived",
                EventVersion = 1,
                EndpointName = "notrelix-workspace-archived-v1",
                BoundedContext = "Workspaces",
                Description = "Workspace archived",
                Maturity = ConsumerMaturity.Stub
            },
            new ConsumerDefinition
            {
                ConsumerName = "WorkspaceUnarchived",
                EventName = "workspace.unarchived",
                EventVersion = 1,
                EndpointName = "notrelix-workspace-unarchived-v1",
                BoundedContext = "Workspaces",
                Description = "Workspace restored",
                Maturity = ConsumerMaturity.Stub
            },
            new ConsumerDefinition
            {
                ConsumerName = "TeamCreated",
                EventName = "team.created",
                EventVersion = 1,
                EndpointName = "notrelix-team-created-v1",
                BoundedContext = "Workspaces",
                Description = "Team created",
                Maturity = ConsumerMaturity.Stub
            },
            new ConsumerDefinition
            {
                ConsumerName = "SpaceCreated",
                EventName = "space.created",
                EventVersion = 1,
                EndpointName = "notrelix-space-created-v1",
                BoundedContext = "Workspaces",
                Description = "Space created",
                Maturity = ConsumerMaturity.Stub
            },

            // WorkManagement (stubs)
            new ConsumerDefinition
            {
                ConsumerName = "BoardRenamed",
                EventName = "board.renamed",
                EventVersion = 1,
                EndpointName = "notrelix-work-board-renamed-v1",
                BoundedContext = "WorkManagement",
                Description = "Board renamed",
                Maturity = ConsumerMaturity.Stub
            },
            new ConsumerDefinition
            {
                ConsumerName = "BoardArchived",
                EventName = "board.archived",
                EventVersion = 1,
                EndpointName = "notrelix-work-board-archived-v1",
                BoundedContext = "WorkManagement",
                Description = "Board archived",
                Maturity = ConsumerMaturity.Stub
            },
            new ConsumerDefinition
            {
                ConsumerName = "BoardUnarchived",
                EventName = "board.unarchived",
                EventVersion = 1,
                EndpointName = "notrelix-work-board-unarchived-v1",
                BoundedContext = "WorkManagement",
                Description = "Board restored",
                Maturity = ConsumerMaturity.Stub
            },
            new ConsumerDefinition
            {
                ConsumerName = "BoardItemRenamed",
                EventName = "board_item.renamed",
                EventVersion = 1,
                EndpointName = "notrelix-work-board-item-renamed-v1",
                BoundedContext = "WorkManagement",
                Description = "Board item renamed",
                Maturity = ConsumerMaturity.Stub
            },
            new ConsumerDefinition
            {
                ConsumerName = "BoardItemMoved",
                EventName = "board_item.moved",
                EventVersion = 2,
                EndpointName = "notrelix-work-board-item-moved-v2",
                BoundedContext = "WorkManagement",
                Description = "Board item moved",
                Maturity = ConsumerMaturity.Stub
            },
            new ConsumerDefinition
            {
                ConsumerName = "BoardItemArchived",
                EventName = "board_item.archived",
                EventVersion = 2,
                EndpointName = "notrelix-work-board-item-archived-v2",
                BoundedContext = "WorkManagement",
                Description = "Board item archived",
                Maturity = ConsumerMaturity.Stub
            },
            new ConsumerDefinition
            {
                ConsumerName = "BoardFieldCreated",
                EventName = "board_field.created",
                EventVersion = 1,
                EndpointName = "notrelix-work-board-field-created-v1",
                BoundedContext = "WorkManagement",
                Description = "Board field created",
                Maturity = ConsumerMaturity.Stub
            },
            new ConsumerDefinition
            {
                ConsumerName = "BoardFieldUpdated",
                EventName = "board_field.updated",
                EventVersion = 1,
                EndpointName = "notrelix-work-board-field-updated-v1",
                BoundedContext = "WorkManagement",
                Description = "Board field updated",
                Maturity = ConsumerMaturity.Stub
            },
            new ConsumerDefinition
            {
                ConsumerName = "BoardFieldDeleted",
                EventName = "board_field.deleted",
                EventVersion = 1,
                EndpointName = "notrelix-work-board-field-deleted-v1",
                BoundedContext = "WorkManagement",
                Description = "Board field deleted",
                Maturity = ConsumerMaturity.Stub
            },
            new ConsumerDefinition
            {
                ConsumerName = "BoardViewCreated",
                EventName = "board_view.created",
                EventVersion = 1,
                EndpointName = "notrelix-work-board-view-created-v1",
                BoundedContext = "WorkManagement",
                Description = "Board view created",
                Maturity = ConsumerMaturity.Stub
            },
            new ConsumerDefinition
            {
                ConsumerName = "BoardViewDeleted",
                EventName = "board_view.deleted",
                EventVersion = 1,
                EndpointName = "notrelix-work-board-view-deleted-v1",
                BoundedContext = "WorkManagement",
                Description = "Board view deleted",
                Maturity = ConsumerMaturity.Stub
            },
            new ConsumerDefinition
            {
                ConsumerName = "LabelCreated",
                EventName = "label.created",
                EventVersion = 1,
                EndpointName = "notrelix-work-label-created-v1",
                BoundedContext = "WorkManagement",
                Description = "Label created",
                Maturity = ConsumerMaturity.Stub
            },
            new ConsumerDefinition
            {
                ConsumerName = "LabelUpdated",
                EventName = "label.updated",
                EventVersion = 1,
                EndpointName = "notrelix-work-label-updated-v1",
                BoundedContext = "WorkManagement",
                Description = "Label updated",
                Maturity = ConsumerMaturity.Stub
            },
            new ConsumerDefinition
            {
                ConsumerName = "ChecklistCreated",
                EventName = "checklist.created",
                EventVersion = 1,
                EndpointName = "notrelix-work-checklist-created-v1",
                BoundedContext = "WorkManagement",
                Description = "Checklist created",
                Maturity = ConsumerMaturity.Stub
            },
            new ConsumerDefinition
            {
                ConsumerName = "ChecklistItemToggled",
                EventName = "checklist_item.toggled",
                EventVersion = 1,
                EndpointName = "notrelix-work-checklist-item-toggled-v1",
                BoundedContext = "WorkManagement",
                Description = "Checklist item toggled",
                Maturity = ConsumerMaturity.Stub
            },

            // Documents
            new ConsumerDefinition
            {
                ConsumerName = "PageBlocksSavedVersionConsumer",
                EventName = "page.blocks-saved",
                EventVersion = 1,
                EndpointName = "notrelix-doc-page-blocks-saved-version-v1",
                BoundedContext = "Documents",
                Description = "Adds an automatic history entry after a saved page edit when the last entry is old enough",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "PageCreated",
                EventName = "page.created",
                EventVersion = 1,
                EndpointName = "notrelix-doc-page-created-v1",
                BoundedContext = "Documents",
                Description = "Page created",
                Maturity = ConsumerMaturity.Stub
            },
            new ConsumerDefinition
            {
                ConsumerName = "PageArchived",
                EventName = "page.archived",
                EventVersion = 1,
                EndpointName = "notrelix-doc-page-archived-v1",
                BoundedContext = "Documents",
                Description = "Page archived",
                Maturity = ConsumerMaturity.Stub
            },

            // Governance
            new ConsumerDefinition
            {
                ConsumerName = "ResourcePermissionGranted",
                EventName = "governance.permission.granted",
                EventVersion = 1,
                EndpointName = "notrelix-governance-permission-granted-v1",
                BoundedContext = "Governance",
                Description = "Resource permission granted",
                Maturity = ConsumerMaturity.Stub
            },
            new ConsumerDefinition
            {
                ConsumerName = "ResourcePermissionRevoked",
                EventName = "governance.permission.revoked",
                EventVersion = 1,
                EndpointName = "notrelix-governance-permission-revoked-v1",
                BoundedContext = "Governance",
                Description = "Resource permission revoked",
                Maturity = ConsumerMaturity.Stub
            },

            new ConsumerDefinition
            {
                ConsumerName = "RealtimeResourceChangedConsumer",
                EventName = "realtime.resource-changed",
                EventVersion = 1,
                EndpointName = "notrelix-realtime-resource-changed-v1",
                BoundedContext = "Realtime",
                Description = "Publishes durable resource changes to the realtime gateway",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "ChatMessageCreatedRealtimeConsumer",
                EventName = "chat.message.created",
                EventVersion = 1,
                EndpointName = "notrelix-chat-message-realtime-v1",
                BoundedContext = "Chat",
                Description = "Publishes a new message to the realtime gateway (channel frame)",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "ChatMessageCreatedUnreadConsumer",
                EventName = "chat.message.created",
                EventVersion = 1,
                EndpointName = "notrelix-chat-message-unread-fan-out-v1",
                BoundedContext = "Chat",
                Description = "Fans out the unread and mention counts of a new message to the per-user stream, apart from the channel frame",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "ChatMessageUpdatedRealtimeConsumer",
                EventName = "chat.message.updated",
                EventVersion = 1,
                EndpointName = "notrelix-chat-message-realtime-v1",
                BoundedContext = "Chat",
                Description = "Publishes an edited message to the realtime gateway (channel frame)",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "ChatMessageDeletedRealtimeConsumer",
                EventName = "chat.message.deleted",
                EventVersion = 1,
                EndpointName = "notrelix-chat-message-realtime-v1",
                BoundedContext = "Chat",
                Description = "Publishes a deleted message (tombstone) to the realtime gateway (channel frame)",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "ChatSpaceChangedRealtimeConsumer",
                EventName = "chat.space.changed",
                EventVersion = 1,
                EndpointName = "notrelix-chat-message-realtime-v1",
                BoundedContext = "Chat",
                Description = "Publishes a pin change of a channel to the realtime gateway (notify-only channel frame; readers refetch the pins)",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "ChatReactionRealtimeConsumer",
                EventName = "chat.reaction.changed",
                EventVersion = 1,
                EndpointName = "notrelix-chat-message-realtime-v1",
                BoundedContext = "Chat",
                Description = "Publishes a reaction change of a channel message to the realtime gateway (compact channel frame; readers apply it or refetch the reaction summary)",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "ChatCallRealtimeConsumer",
                EventName = "chat.call.changed",
                EventVersion = 1,
                EndpointName = "notrelix-chat-message-realtime-v1",
                BoundedContext = "Chat",
                Description = "Publishes a call state change to the realtime gateway (chat.call.v1 on the channel stream of the space and, while a conversation call rings, on the stream of each invited person)",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "ChatCallParticipantRevokedConsumer",
                EventName = "chat.call.participant-revoked",
                EventVersion = 1,
                EndpointName = "notrelix-chat-call-participant-revoked-v1",
                BoundedContext = "Chat",
                Description = "Drops a person released from a call because their access ended from the media room through the media gateway; retried until it succeeds",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "ChatCallParticipantPermissionChangedConsumer",
                EventName = "chat.call.participant-permission-changed",
                EventVersion = 1,
                EndpointName = "notrelix-chat-call-participant-permission-changed-v1",
                BoundedContext = "Chat",
                Description = "Applies a changed right to publish to a person's live media connection through the media gateway; retried until it succeeds",
                OrderingRequired = true,
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "ChatNotificationIntentConsumer",
                EventName = "chat.message.created",
                EventVersion = 1,
                EndpointName = "notrelix-chat-notification-intent-v1",
                BoundedContext = "Chat",
                Description = "Maps a new message to notification intents (mention, direct or group message, followed thread reply, @channel) and hands them to Collaboration, which applies preferences and writes the Inbox notification once per message, recipient and reason",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "ChatMessageRemovedNotificationConsumer",
                EventName = "chat.message.deleted",
                EventVersion = 1,
                EndpointName = "notrelix-chat-message-removed-notification-v1",
                BoundedContext = "Chat",
                Description = "Tells the author that a moderator removed their message and hands the notice to Collaboration, which writes the Inbox notification once per message and recipient",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "ChatMessageAttachmentRealtimeConsumer",
                EventName = "chat.message.attachment.changed",
                EventVersion = 1,
                EndpointName = "notrelix-chat-message-realtime-v1",
                BoundedContext = "Chat",
                Description = "Publishes a file added to or removed from a channel message to the realtime gateway (compact channel frame; readers patch the message's file list or refetch it)",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "ChatWorkspaceMemberRemovedConsumer",
                EventName = "workspace.member.removed",
                EventVersion = 1,
                EndpointName = "notrelix-chat-workspace-member-removed-v1",
                BoundedContext = "Chat",
                Description = "Ends the channel memberships of a person removed from or leaving a Workspace and signals the access change per channel",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "BoardItemMemberAssignedAutomationConsumer",
                EventName = "work-management.board-item-member-assigned",
                EventVersion = 1,
                EndpointName = "notrelix-automation-board-item-member-assigned-v1",
                BoundedContext = "Automation",
                Description = "Evaluates item-assignment automation rules after commit",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "BoardItemMovedAutomationConsumer",
                EventName = "board_item.moved",
                EventVersion = 2,
                EndpointName = "notrelix-automation-board-item-moved-v2",
                BoundedContext = "Automation",
                Description = "Evaluates item-moved automation rules after commit",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "BoardItemCreatedAutomationConsumer",
                EventName = "board.item.created",
                EventVersion = 2,
                EndpointName = "notrelix-automation-board-item-created-v2",
                BoundedContext = "Automation",
                Description = "Evaluates item-created automation rules after commit",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "BoardArchivedAutomationConsumer",
                EventName = "board.archived",
                EventVersion = 1,
                EndpointName = "notrelix-automation-board-archived-v1",
                BoundedContext = "Automation",
                Description = "Pauses the Active rules of an archived board, recorded as paused by the board archive",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "BoardUnarchivedAutomationConsumer",
                EventName = "board.unarchived",
                EventVersion = 1,
                EndpointName = "notrelix-automation-board-unarchived-v1",
                BoundedContext = "Automation",
                Description = "Resumes the rules an archive of the board paused; rules stopped for other reasons stay stopped",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "AutomationMoveItemDispatchConsumer",
                EventName = "automation.move-item-requested",
                EventVersion = 1,
                EndpointName = "notrelix-automation-move-item-dispatch-v1",
                BoundedContext = "Automation",
                Description = "Executes automation MoveItem actions through the Automation→Work port",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "AutomationExecutionRealtimeConsumer",
                EventName = "automation.execution-changed",
                EventVersion = 1,
                EndpointName = "notrelix-automation-execution-realtime-v1",
                BoundedContext = "Automation",
                Description = "Publishes a run's state change to the realtime gateway (notify-only frame on the rule's Board stream; viewers refetch the run log)",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "WorkspaceMemberRemovedAutomationConsumer",
                EventName = "workspace.member.removed",
                EventVersion = 1,
                EndpointName = "notrelix-automation-workspace-member-removed-v1",
                BoundedContext = "Automation",
                Description = "Disables the automation rules a removed member runs (AUT-020)",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "WorkspaceMemberSuspendedAutomationConsumer",
                EventName = "workspace.member.suspended",
                EventVersion = 1,
                EndpointName = "notrelix-automation-workspace-member-suspended-v1",
                BoundedContext = "Automation",
                Description = "Disables the automation rules a suspended member runs (AUT-020)",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "WorkspaceMemberRoleChangedAutomationConsumer",
                EventName = "workspace.member.role-changed",
                EventVersion = 1,
                EndpointName = "notrelix-automation-workspace-member-role-changed-v1",
                BoundedContext = "Automation",
                Description = "Disables the automation rules a demoted member runs (AUT-020)",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "N8nDispatchConsumer",
                EventName = "automation.n8n-dispatch-requested",
                EventVersion = 1,
                EndpointName = "notrelix-automation-n8n-dispatch-v1",
                BoundedContext = "Automation",
                Description = "Dispatches durable automation executions to n8n",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "CalendarEventChangedConsumer",
                EventName = "integrations.calendar-event-changed",
                EventVersion = 1,
                EndpointName = "notrelix-work-calendar-event-changed-v1",
                BoundedContext = "WorkManagement",
                Description = "Applies the provider's title and date to the linked item",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "CalendarWebhookProcessingRequestedConsumer",
                EventName = "integrations.calendar-webhook-processing-requested",
                EventVersion = 1,
                EndpointName = "notrelix-integrations-calendar-webhook-processing-requested-v1",
                BoundedContext = "Integrations",
                Description = "Executes the provider-neutral calendar webhook processing seam under the derived tenant (Wave E)",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "RepositoryWebhookReceivedConsumer",
                EventName = "integrations.repository-webhook-received",
                EventVersion = 1,
                EndpointName = "notrelix-integrations-repository-webhook-received-v1",
                BoundedContext = "Integrations",
                Description = "Turns a verified GitHub delivery into the provider fact",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "ProviderEventAutomationConsumer",
                EventName = "integrations.provider-event-received",
                EventVersion = 1,
                EndpointName = "notrelix-automation-provider-event-v1",
                BoundedContext = "Automation",
                Description = "Starts the workspace rules that wait for a provider event",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "CalendarSyncRequestedConsumer",
                EventName = "integrations.calendar-sync-requested",
                EventVersion = 1,
                EndpointName = "notrelix-integrations-calendar-sync-requested-v1",
                BoundedContext = "Integrations",
                Description = "Runs one calendar sync: reads the provider changes and reconciles them page by page",
                Maturity = ConsumerMaturity.Implemented
            },

            new ConsumerDefinition
            {
                ConsumerName = "BoardItemCreatedWebhookFanOutConsumer",
                EventName = "board.item.created",
                EventVersion = 2,
                EndpointName = "notrelix-integrations-webhook-fanout-item-created-v1",
                BoundedContext = "Integrations",
                Description = "Delivers item.created to the Workspace's active outgoing webhooks",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "BoardItemRenamedWebhookFanOutConsumer",
                EventName = "board_item.renamed",
                EventVersion = 1,
                EndpointName = "notrelix-integrations-webhook-fanout-item-renamed-v1",
                BoundedContext = "Integrations",
                Description = "Delivers item.updated to the Workspace's active outgoing webhooks",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "BoardItemFieldChangedWebhookFanOutConsumer",
                EventName = "board.item.field_value.changed",
                EventVersion = 1,
                EndpointName = "notrelix-integrations-webhook-fanout-item-field-v1",
                BoundedContext = "Integrations",
                Description = "Delivers item.updated and item.status_changed to the Workspace's active outgoing webhooks",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "CommentCreatedWebhookFanOutConsumer",
                EventName = "comment.created",
                EventVersion = 1,
                EndpointName = "notrelix-integrations-webhook-fanout-comment-v1",
                BoundedContext = "Integrations",
                Description = "Delivers comment.added to the Workspace's active outgoing webhooks",
                Maturity = ConsumerMaturity.Implemented
            },
            new ConsumerDefinition
            {
                ConsumerName = "IntegrationWebhookDispatchRequestedConsumer",
                EventName = "integrations.webhook-dispatch-requested",
                EventVersion = 1,
                EndpointName = "notrelix-integrations-webhook-dispatch-v1",
                BoundedContext = "Integrations",
                Description = "Delivers one signed message to an outgoing webhook connection and records the outcome on it",
                Maturity = ConsumerMaturity.Implemented
            },

            // Billing (stub)
            new ConsumerDefinition
            {
                ConsumerName = "SubscriptionCanceled",
                EventName = "subscription.canceled",
                EventVersion = 1,
                EndpointName = "notrelix-billing-subscription-canceled-v1",
                BoundedContext = "Billing",
                Description = "Subscription canceled",
                Maturity = ConsumerMaturity.Stub
            }
        ];
    }
}

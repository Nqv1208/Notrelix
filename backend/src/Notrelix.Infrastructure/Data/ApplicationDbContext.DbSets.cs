// Account
using Notrelix.Domain.Accounts.Accounts;
using Notrelix.Domain.Accounts.Audit;
using Notrelix.Domain.Accounts.Domains;
using Notrelix.Domain.Accounts.IdentityProviders;
using Notrelix.Domain.Accounts.Invitations;
using Notrelix.Domain.Accounts.Members;
using Notrelix.Domain.Identity.Sso;
using Notrelix.Domain.Accounts.Regions;
using Notrelix.Domain.Accounts.Scim;
using Notrelix.Application.Features.Accounts.Abstractions.Records;
using Notrelix.Domain.Accounts.WorkspaceRoutes;

// Identity
using Notrelix.Domain.Identity.Mfa;
using Notrelix.Domain.Identity.OAuth;
using Notrelix.Domain.Identity.Profiles;
using Notrelix.Domain.Identity.Security;
using Notrelix.Domain.Identity.Sessions;
using Notrelix.Domain.Identity.Tokens;
using Notrelix.Domain.Identity.Users;

// Workspace
using Notrelix.Domain.Workspaces.Invitations;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Domain.Workspaces.Spaces;
using Notrelix.Domain.Workspaces.Teams;
using Notrelix.Domain.Workspaces.Workspaces;

// Documents
using Notrelix.Domain.Documents.Blocks;
using Notrelix.Domain.Documents.Collab;
using Notrelix.Domain.Documents.Pages;
using Notrelix.Domain.Documents.Templates;
using Notrelix.Domain.Documents.Versions;

// Workspaces navigation
using Notrelix.Domain.Workspaces.Navigation;

// WorkManagement
using Notrelix.Domain.WorkManagement.Approvals;
using Notrelix.Domain.WorkManagement.BoardGroups;
using Notrelix.Domain.WorkManagement.Boards;
using Notrelix.Domain.WorkManagement.Checklists;
using Notrelix.Domain.WorkManagement.Fields;
using Notrelix.Domain.WorkManagement.Forms;
using Notrelix.Domain.WorkManagement.Items;
using Notrelix.Domain.WorkManagement.Labels;
using Notrelix.Domain.WorkManagement.Relations;
using Notrelix.Domain.WorkManagement.Templates;
using Notrelix.Domain.WorkManagement.Views;
using Notrelix.Domain.WorkManagement.Workload;

// Collaboration
using Notrelix.Domain.Collaboration.Attachments;
using Notrelix.Domain.Collaboration.Comments;
using Notrelix.Domain.Collaboration.Mentions;
using Notrelix.Domain.Collaboration.Preferences;
using Notrelix.Domain.Collaboration.Presence;
using Notrelix.Domain.Collaboration.Reactions;
using Notrelix.Domain.Collaboration.ReadStates;
using Notrelix.Domain.Collaboration.Watchers;

// Governance
using Notrelix.Domain.Governance.Permissions;
using Notrelix.Domain.Governance.Policies;
using Notrelix.Domain.Governance.Roles;
using Notrelix.Domain.Governance.ShareLinks;
using Notrelix.Domain.Governance.Templates;

// Automation
using Notrelix.Domain.Automation.Agents;
using Notrelix.Domain.Automation.Executions;
using Notrelix.Domain.Automation.Rules;
using Notrelix.Domain.Automation.Scheduled;
using Notrelix.Domain.Automation.Templates;

// Integrations
using Notrelix.Domain.Integrations.Calendar;
using Notrelix.Domain.Integrations.Connections;
using Notrelix.Domain.Integrations.Sync;
using Notrelix.Domain.Integrations.Webhooks;
using Notrelix.Domain.Integrations.Webhooks.Events;

// Billing
using Notrelix.Domain.Billing.Customers;
using Notrelix.Domain.Billing.Entitlements;
using Notrelix.Domain.Billing.BillingEvents;
using Notrelix.Domain.Billing.Payments;
using Notrelix.Domain.Billing.Plans;
using Notrelix.Domain.Billing.Operations;
using Notrelix.Domain.Billing.Sales;
using Notrelix.Domain.Billing.Subscriptions;
using Notrelix.Domain.Billing.Usage;

// Analytics
using Notrelix.Domain.Analytics.Dashboards;
using Notrelix.Domain.Analytics.Snapshots;

// Infrastructure projections & records
using Notrelix.Infrastructure.Data.Analytics;
using Notrelix.Infrastructure.Data.Audit;
using Notrelix.Infrastructure.Data.Authz;
using Notrelix.Infrastructure.Data.Events;
using Notrelix.Infrastructure.Data.Governance.Projections;
using Notrelix.Infrastructure.Data.Messaging;
using Notrelix.Infrastructure.Data.Notifications;
using Notrelix.Infrastructure.Data.Ops.Entities;
using Notrelix.Infrastructure.Data.Projections.Activity;
using Notrelix.Infrastructure.Data.Projections.Search;

namespace Notrelix.Infrastructure.Data;

public partial class ApplicationDbContext
{
    // Account
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<AccountMember> AccountMembers => Set<AccountMember>();
    public DbSet<AccountInvitation> AccountInvitations => Set<AccountInvitation>();
    public DbSet<AccountDomain> AccountDomains => Set<AccountDomain>();
    public DbSet<AccountAdminChange> AccountAdminChanges => Set<AccountAdminChange>();
    public DbSet<AccountSettingRecord> AccountSettingsEntities => Set<AccountSettingRecord>();
    public DbSet<AccountRegion> AccountRegions => Set<AccountRegion>();
    public DbSet<AccountIdentityProvider> AccountIdentityProviders => Set<AccountIdentityProvider>();
    public DbSet<ScimDirectory> ScimDirectories => Set<ScimDirectory>();
    public DbSet<ScimSyncRun> ScimSyncRuns => Set<ScimSyncRun>();
    public DbSet<ScimUser> ScimUsers => Set<ScimUser>();
    public DbSet<WorkspaceRoute> WorkspaceRoutes => Set<WorkspaceRoute>();

    // Identity
    public DbSet<User> Users => Set<User>();
    public DbSet<UserProfile> UserProfiles => Set<UserProfile>();
    public DbSet<UserSession> Sessions => Set<UserSession>();
    public DbSet<OAuthAccount> OAuthAccounts => Set<OAuthAccount>();
    public DbSet<SsoIdentity> SsoIdentities => Set<SsoIdentity>();
    public DbSet<UserSecuritySettings> UserSecuritySettings => Set<UserSecuritySettings>();
    public DbSet<UserMfaMethod> UserMfaMethods => Set<UserMfaMethod>();
    public DbSet<MfaRecoveryBatch> MfaRecoveryBatches => Set<MfaRecoveryBatch>();
    public DbSet<UserLoginAttempt> UserLoginAttempts => Set<UserLoginAttempt>();
    public DbSet<SecurityActivityEntry> SecurityActivity => Set<SecurityActivityEntry>();
    public DbSet<EmailVerificationToken> EmailVerificationTokens => Set<EmailVerificationToken>();
    public DbSet<PasswordResetToken> PasswordResetTokens => Set<PasswordResetToken>();
    public DbSet<ApiToken> ApiTokens => Set<ApiToken>();

    // Workspace
    public DbSet<Workspace> Workspaces => Set<Workspace>();
    public DbSet<WorkspaceMember> WorkspaceMembers => Set<WorkspaceMember>();
    public DbSet<WorkspaceInvitation> WorkspaceInvitations => Set<WorkspaceInvitation>();
    public DbSet<Space> Spaces => Set<Space>();
    public DbSet<SpaceMember> SpaceMembers => Set<SpaceMember>();
    public DbSet<Notrelix.Infrastructure.Data.Workspaces.SpacePathRecord> SpacePaths => Set<Notrelix.Infrastructure.Data.Workspaces.SpacePathRecord>();
    public DbSet<Team> Teams => Set<Team>();
    public DbSet<TeamMember> TeamMembers => Set<TeamMember>();
    public DbSet<RecentResource> RecentResources => Set<RecentResource>();
    public DbSet<PinnedResource> PinnedResources => Set<PinnedResource>();
    public DbSet<Notrelix.Domain.Workspaces.Onboarding.OnboardingDraft> OnboardingDrafts => Set<Notrelix.Domain.Workspaces.Onboarding.OnboardingDraft>();
    public DbSet<Notrelix.Domain.Workspaces.Onboarding.GettingStartedDismissal> GettingStartedDismissals => Set<Notrelix.Domain.Workspaces.Onboarding.GettingStartedDismissal>();

    // Document
    public DbSet<Page> Pages => Set<Page>();
    public DbSet<Block> Blocks => Set<Block>();
    public DbSet<DocumentVersion> DocumentVersions => Set<DocumentVersion>();
    public DbSet<PageCollabState> PageCollabStates => Set<PageCollabState>();
    public DbSet<PageCollabUpdate> PageCollabUpdates => Set<PageCollabUpdate>();
    public DbSet<PageTemplate> PageTemplates => Set<PageTemplate>();

    // Board / WorkManagement
    public DbSet<Board> Boards => Set<Board>();
    public DbSet<BoardGroup> BoardGroups => Set<BoardGroup>();
    public DbSet<BoardField> BoardFields => Set<BoardField>();
    public DbSet<FieldOption> FieldOptions => Set<FieldOption>();
    public DbSet<BoardView> BoardViews => Set<BoardView>();
    public DbSet<BoardViewPin> BoardViewPins => Set<BoardViewPin>();
    public DbSet<BoardViewUserPreference> BoardViewUserPreferences => Set<BoardViewUserPreference>();
    public DbSet<SavedFilter> SavedFilters => Set<SavedFilter>();
    public DbSet<BoardItem> BoardItems => Set<BoardItem>();
    public DbSet<BoardItemValue> BoardItemValues => Set<BoardItemValue>();
    public DbSet<BoardItemMember> BoardItemMembers => Set<BoardItemMember>();
    public DbSet<BoardItemReminder> BoardItemReminders => Set<BoardItemReminder>();
    public DbSet<BoardItemKeyAlias> BoardItemKeyAliases => Set<BoardItemKeyAlias>();
    public DbSet<BoardItemVote> BoardItemVotes => Set<BoardItemVote>();
    public DbSet<BoardItemView> BoardItemViews => Set<BoardItemView>();
    public DbSet<BoardItemLabel> BoardItemLabels => Set<BoardItemLabel>();
    public DbSet<BoardItemLink> BoardItemLinks => Set<BoardItemLink>();
    public DbSet<Label> Labels => Set<Label>();
    public DbSet<Checklist> Checklists => Set<Checklist>();
    public DbSet<ChecklistItem> ChecklistItems => Set<ChecklistItem>();
    public DbSet<BoardMember> BoardMembers => Set<BoardMember>();
    public DbSet<BoardSubscriber> BoardSubscribers => Set<BoardSubscriber>();
    public DbSet<BoardRelation> BoardRelations => Set<BoardRelation>();
    public DbSet<BoardItemConnection> BoardItemConnections => Set<BoardItemConnection>();
    public DbSet<MirrorValueSnapshot> MirrorValueSnapshots => Set<MirrorValueSnapshot>();
    public DbSet<ItemDependency> ItemDependencies => Set<ItemDependency>();
    public DbSet<TimeTrackingEntry> TimeTrackingEntries => Set<TimeTrackingEntry>();
    public DbSet<RelationFieldConfig> RelationFieldConfigs => Set<RelationFieldConfig>();
    public DbSet<Form> Forms => Set<Form>();
    public DbSet<FormQuestion> FormQuestions => Set<FormQuestion>();
    public DbSet<FormSubmission> FormSubmissions => Set<FormSubmission>();
    public DbSet<ApprovalRequest> ApprovalRequests => Set<ApprovalRequest>();
    public DbSet<ApprovalStep> ApprovalSteps => Set<ApprovalStep>();
    public DbSet<WorkloadAllocation> WorkloadAllocations => Set<WorkloadAllocation>();
    public DbSet<BoardTemplate> BoardTemplates => Set<BoardTemplate>();
    public DbSet<ItemTemplate> ItemTemplates => Set<ItemTemplate>();

    // Calendar / Integration
    public DbSet<CalendarIntegration> CalendarIntegrations => Set<CalendarIntegration>();
    public DbSet<Notrelix.Domain.Integrations.Repositories.RepositoryLink> RepositoryLinks => Set<Notrelix.Domain.Integrations.Repositories.RepositoryLink>();
    public DbSet<Notrelix.Domain.Integrations.Repositories.RepositoryIssueLink> RepositoryIssueLinks => Set<Notrelix.Domain.Integrations.Repositories.RepositoryIssueLink>();
    public DbSet<CalendarEvent> CalendarEvents => Set<CalendarEvent>();
    public DbSet<CalendarEventLink> CalendarEventLinks => Set<CalendarEventLink>();
    public DbSet<IntegrationConnection> IntegrationConnections => Set<IntegrationConnection>();
    public DbSet<IntegrationScope> IntegrationScopes => Set<IntegrationScope>();
    public DbSet<IntegrationSecretVersion> IntegrationSecretVersions => Set<IntegrationSecretVersion>();
    public DbSet<IntegrationSyncCursor> IntegrationSyncCursors => Set<IntegrationSyncCursor>();
    public DbSet<WebhookSubscription> WebhookSubscriptions => Set<WebhookSubscription>();
    public DbSet<WebhookDelivery> WebhookDeliveries => Set<WebhookDelivery>();
    public DbSet<OutboundDeliveryLogEntry> OutboundDeliveryLog => Set<OutboundDeliveryLogEntry>();
    public DbSet<InboundWebhookEvent> InboundWebhookEvents => Set<InboundWebhookEvent>();
    public DbSet<global::Notrelix.Infrastructure.Data.Integrations.InboundWebhookReceipt> InboundWebhookReceipts => Set<global::Notrelix.Infrastructure.Data.Integrations.InboundWebhookReceipt>();
    public DbSet<global::Notrelix.Infrastructure.Data.Integrations.IntegrationSecretBlob> IntegrationSecretBlobs => Set<global::Notrelix.Infrastructure.Data.Integrations.IntegrationSecretBlob>();

    // Automation
    public DbSet<AutomationRule> AutomationRules => Set<AutomationRule>();
    public DbSet<AutomationExecution> AutomationExecutions => Set<AutomationExecution>();
    public DbSet<ScheduledJob> ScheduledJobs => Set<ScheduledJob>();
    public DbSet<Notrelix.Domain.Automation.Switch.WorkspaceAutomationSwitch> WorkspaceAutomationSwitches => Set<Notrelix.Domain.Automation.Switch.WorkspaceAutomationSwitch>();
    public DbSet<AutomationTemplate> AutomationTemplates => Set<AutomationTemplate>();
    public DbSet<AiAgent> AiAgents => Set<AiAgent>();
    public DbSet<AiAgentRun> AiAgentRuns => Set<AiAgentRun>();

    // Governance
    public DbSet<ResourcePermission> ResourcePermissions => Set<ResourcePermission>();
    public DbSet<Notrelix.Domain.Governance.AccessChanges.ResourceAccessChange> ResourceAccessChanges => Set<Notrelix.Domain.Governance.AccessChanges.ResourceAccessChange>();
    public DbSet<FieldPermission> FieldPermissions => Set<FieldPermission>();
    public DbSet<PermissionRule> PermissionRules => Set<PermissionRule>();
    public DbSet<CustomRole> CustomRoles => Set<CustomRole>();
    public DbSet<CustomRolePermission> CustomRolePermissions => Set<CustomRolePermission>();
    public DbSet<MemberRoleAssignment> MemberRoleAssignments => Set<MemberRoleAssignment>();
    public DbSet<CustomRoleChange> CustomRoleChanges => Set<CustomRoleChange>();
    public DbSet<ShareLink> ShareLinks => Set<ShareLink>();
    public DbSet<WorkspacePolicy> WorkspacePolicies => Set<WorkspacePolicy>();
    public DbSet<PermissionTemplate> PermissionTemplates => Set<PermissionTemplate>();

    // Chat (the Workspaces Space keeps the name Spaces; the Chat space is ChatSpaces)
    public DbSet<Notrelix.Domain.Chat.Spaces.Space> ChatSpaces => Set<Notrelix.Domain.Chat.Spaces.Space>();
    public DbSet<Notrelix.Domain.Chat.Spaces.Membership> ChatMemberships => Set<Notrelix.Domain.Chat.Spaces.Membership>();
    public DbSet<Notrelix.Domain.Chat.Spaces.ChannelGroup> ChatChannelGroups => Set<Notrelix.Domain.Chat.Spaces.ChannelGroup>();
    public DbSet<Notrelix.Domain.Chat.Messages.Message> ChatMessages => Set<Notrelix.Domain.Chat.Messages.Message>();
    public DbSet<Notrelix.Domain.Chat.Messages.MessageThread> ChatThreads => Set<Notrelix.Domain.Chat.Messages.MessageThread>();
    public DbSet<Notrelix.Domain.Chat.Messages.ThreadFollower> ChatThreadFollowers => Set<Notrelix.Domain.Chat.Messages.ThreadFollower>();
    public DbSet<Notrelix.Domain.Chat.Messages.Pin> ChatPins => Set<Notrelix.Domain.Chat.Messages.Pin>();
    public DbSet<Notrelix.Domain.Chat.Messages.Reaction> ChatReactions => Set<Notrelix.Domain.Chat.Messages.Reaction>();
    public DbSet<Notrelix.Domain.Chat.Messages.MessageMention> ChatMessageMentions => Set<Notrelix.Domain.Chat.Messages.MessageMention>();
    public DbSet<Notrelix.Domain.Chat.Permissions.ChannelPermissionOverride> ChatPermissionOverrides => Set<Notrelix.Domain.Chat.Permissions.ChannelPermissionOverride>();
    public DbSet<Notrelix.Domain.Chat.Spaces.DirectPair> ChatDirectPairs => Set<Notrelix.Domain.Chat.Spaces.DirectPair>();
    public DbSet<Notrelix.Domain.Chat.Spaces.PersonBlock> ChatBlocks => Set<Notrelix.Domain.Chat.Spaces.PersonBlock>();
    public DbSet<Notrelix.Domain.Chat.Calls.Call> ChatCalls => Set<Notrelix.Domain.Chat.Calls.Call>();
    public DbSet<Notrelix.Domain.Chat.Calls.CallParticipant> ChatCallParticipants => Set<Notrelix.Domain.Chat.Calls.CallParticipant>();
    public DbSet<Notrelix.Domain.Chat.Retention.RetentionPolicy> ChatRetentionPolicies => Set<Notrelix.Domain.Chat.Retention.RetentionPolicy>();
    public DbSet<Notrelix.Domain.Chat.Exports.ChatExportJob> ChatExportJobs => Set<Notrelix.Domain.Chat.Exports.ChatExportJob>();

    // Collaboration
    public DbSet<Comment> Comments => Set<Comment>();
    public DbSet<Mention> PageMentions => Set<Mention>();
    public DbSet<Reaction> Reactions => Set<Reaction>();
    public DbSet<Attachment> Attachments => Set<Attachment>();
    public DbSet<PendingAttachmentUpload> PendingAttachmentUploads => Set<PendingAttachmentUpload>();
    public DbSet<ResourceWatcher> ResourceWatchers => Set<ResourceWatcher>();
    public DbSet<PresenceSession> PresenceSessions => Set<PresenceSession>();

    // Billing
    public DbSet<Plan> Plans => Set<Plan>();
    public DbSet<PlanLimit> PlanLimits => Set<PlanLimit>();
    public DbSet<PlanPrice> PlanPrices => Set<PlanPrice>();
    public DbSet<Subscription> Subscriptions => Set<Subscription>();
    public DbSet<SubscriptionItem> SubscriptionItems => Set<SubscriptionItem>();
    public DbSet<PaymentMethod> PaymentMethods => Set<PaymentMethod>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<InvoiceLineItem> InvoiceLineItems => Set<InvoiceLineItem>();
    public DbSet<BillingEvent> BillingEvents => Set<BillingEvent>();
    public DbSet<BillingCustomer> BillingCustomers => Set<BillingCustomer>();
    public DbSet<InvoiceProfile> InvoiceProfiles => Set<InvoiceProfile>();
    public DbSet<SalesRequest> SalesRequests => Set<SalesRequest>();
    public DbSet<BillingOperation> BillingOperations => Set<BillingOperation>();
    public DbSet<Entitlement> Entitlements => Set<Entitlement>();
    public DbSet<UsageMetric> UsageMetrics => Set<UsageMetric>();
    public DbSet<UsageMetricHistory> UsageMetricHistories => Set<UsageMetricHistory>();
    public DbSet<FeatureUsageLedger> FeatureUsageLedger => Set<FeatureUsageLedger>();
    public DbSet<WorkspaceFeatureUsage> WorkspaceFeatureUsages => Set<WorkspaceFeatureUsage>();

    // Search projections
    public DbSet<SearchDocumentRecord> SearchDocuments => Set<SearchDocumentRecord>();
    public DbSet<SearchIndexJobRecord> SearchIndexJobs => Set<SearchIndexJobRecord>();

    // Ops infrastructure records
    public DbSet<Notrelix.Infrastructure.Operations.Idempotency.IdempotencyRecord> IdempotencyRecords => Set<Notrelix.Infrastructure.Operations.Idempotency.IdempotencyRecord>();
    public DbSet<ImportJobRecord> ImportJobs => Set<ImportJobRecord>();
    public DbSet<ExportJobRecord> ExportJobs => Set<ExportJobRecord>();
    public DbSet<JobLockRecord> JobLocks => Set<JobLockRecord>();

    // Governance permission cache
    public DbSet<ResourcePermissionInheritanceCacheEntry> PermissionCache => Set<ResourcePermissionInheritanceCacheEntry>();

    // Analytics
    public DbSet<Dashboard> Dashboards => Set<Dashboard>();
    public DbSet<DashboardWidget> DashboardWidgets => Set<DashboardWidget>();
    public DbSet<DashboardSource> DashboardSources => Set<DashboardSource>();
    public DbSet<ReportingSnapshot> ReportingSnapshots => Set<ReportingSnapshot>();
    public DbSet<Notrelix.Domain.Analytics.Schedules.ReportSchedule> ReportSchedules => Set<Notrelix.Domain.Analytics.Schedules.ReportSchedule>();
    public DbSet<Application.Features.Analytics.Projections.WorkItemPlacement.WorkspaceWorkItemPlacementProjection> WorkspaceWorkItemPlacements => Set<Application.Features.Analytics.Projections.WorkItemPlacement.WorkspaceWorkItemPlacementProjection>();

    public DbSet<Analytics.ProjectionCheck> ProjectionChecks => Set<Analytics.ProjectionCheck>();

    // Enterprise event store
    public DbSet<DomainEventLog> DomainEventLogs => Set<DomainEventLog>();

    // Enterprise messaging
    public DbSet<MessagingOutboxMessage> MessagingOutboxMessages => Set<MessagingOutboxMessage>();
    public DbSet<OutboxDeliveryAttempt> OutboxDeliveryAttempts => Set<OutboxDeliveryAttempt>();
    public DbSet<MessagingProcessedEvent> MessagingProcessedEvents => Set<MessagingProcessedEvent>();
    public DbSet<MessagingStreamSequence> MessagingStreamSequences => Set<MessagingStreamSequence>();
    public DbSet<MessagingStreamCursor> MessagingStreamCursors => Set<MessagingStreamCursor>();
    public DbSet<MessagingParkedEvent> MessagingParkedEvents => Set<MessagingParkedEvent>();

    // Enterprise notifications
    public DbSet<EmailOutboxMessage> EmailOutboxMessages => Set<EmailOutboxMessage>();
    public DbSet<EmailDeliveryAttempt> EmailDeliveryAttempts => Set<EmailDeliveryAttempt>();

    // Canonical notifications
    public DbSet<NotificationItemRecord> NotificationItems => Set<NotificationItemRecord>();
    public DbSet<NotificationRecipientRecord> NotificationRecipients => Set<NotificationRecipientRecord>();
    public DbSet<NotificationPreferenceSet> NotificationPreferenceSets => Set<NotificationPreferenceSet>();
    public DbSet<NotificationCounterRecord> NotificationCounters => Set<NotificationCounterRecord>();
    public DbSet<NotificationThreadMuteRecord> NotificationThreadMutes => Set<NotificationThreadMuteRecord>();

    // Collaboration read states
    public DbSet<ResourceReadState> ResourceReadStates => Set<ResourceReadState>();

    // Enterprise audit
    public DbSet<AuditLog> EnterpriseAuditLogs => Set<AuditLog>();
    public DbSet<SecurityEvent> EnterpriseSecurityEvents => Set<SecurityEvent>();

    // Enterprise analytics
    public DbSet<WorkspaceUsageDaily> WorkspaceUsageDaily => Set<WorkspaceUsageDaily>();
    public DbSet<FeatureUsageDaily> FeatureUsageDaily => Set<FeatureUsageDaily>();

    // Enterprise authz
    public DbSet<AccessGrant> AccessGrants => Set<AccessGrant>();

    // Activity projection
    public DbSet<WorkspaceActivityLogRecord> WorkspaceActivityLogs => Set<WorkspaceActivityLogRecord>();
    public DbSet<ActivityReadStateRecord> ActivityReadStates => Set<ActivityReadStateRecord>();

    // Platform operator console
    public DbSet<Notrelix.Domain.Operators.OperatorAccount> OperatorAccounts => Set<Notrelix.Domain.Operators.OperatorAccount>();
    public DbSet<Notrelix.Domain.Operators.OperatorAuditEntry> OperatorAudit => Set<Notrelix.Domain.Operators.OperatorAuditEntry>();
    public DbSet<Notrelix.Domain.Operators.OperatorOperation> OperatorOperations => Set<Notrelix.Domain.Operators.OperatorOperation>();
}

using Notrelix.Infrastructure.BackgroundJobs;
using Notrelix.Infrastructure.Messaging.Options;
using Notrelix.Infrastructure.Options;
using Notrelix.Infrastructure.Storage;

namespace Notrelix.Infrastructure;

/// <summary>
/// Background workers: outbox dispatcher, email dispatcher and attachment object reaper, security activity retention and the Chat retention and export jobs.
/// Business automation dispatch is durable outbox/broker-driven — no process-local queue.
/// </summary>
public static class BackgroundJobsRegistration
{
    /// <summary>
    /// Registers the worker's hosted services only when the <c>worker</c> role is selected. Options,
    /// validators and the scoped runners stay registered in every role: they start no background activity.
    /// </summary>
    public static IServiceCollection AddBackgroundJobs(
        this IServiceCollection services, IConfiguration configuration, RuntimeRoles? roles = null)
    {
        var runsWorker = (roles ?? RuntimeRoles.All).RunsWorker;
        void AddWorker<THosted>() where THosted : class, IHostedService
        {
            if (runsWorker)
            {
                services.AddHostedService<THosted>();
            }
        }

        services.AddOptions<OutboxDispatchOptions>()
            .Bind(configuration.GetSection(OutboxDispatchOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<OutboxDispatchOptions>, OutboxDispatchOptionsValidator>();
        AddWorker<OutboxDispatcher>();

        // Ordered delivery: parked events whose predecessor never came are dead-lettered after the gap timeout (options: AddMessaging).
        AddWorker<OrderedStreamGapSweeper>();

        // Billing: stored provider events are applied to subscription state, one event at a time, off the webhook request.
        services.AddOptions<BillingEventProcessingOptions>()
            .Bind(configuration.GetSection(BillingEventProcessingOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<BillingEventProcessingOptions>, BillingEventProcessingOptionsValidator>();
        AddWorker<BillingEventProcessingService>();

        // Billing: the provider call of each checkout or portal operation is made here, off the request.
        services.AddOptions<BillingOperationProcessingOptions>()
            .Bind(configuration.GetSection(BillingOperationProcessingOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<BillingOperationProcessingOptions>, BillingOperationProcessingOptionsValidator>();
        AddWorker<BillingOperationProcessingService>();
        // Billing: default Free subscriptions, trial end, Free renewal and expiry of platform-managed subscriptions.
        services.AddOptions<BillingLifecycleOptions>()
            .Bind(configuration.GetSection(BillingLifecycleOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<BillingLifecycleOptions>, BillingLifecycleOptionsValidator>();
        AddWorker<BillingLifecycleService>();
        // Billing: the Owners are told once per period when the default card is about to expire, has expired or was declined.
        services.AddOptions<PaymentMethodNoticeOptions>()
            .Bind(configuration.GetSection(PaymentMethodNoticeOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<PaymentMethodNoticeOptions>, PaymentMethodNoticeOptionsValidator>();
        AddWorker<PaymentMethodNoticeService>();
        AddWorker<EmailDispatcher>();

        // Attachment object lifecycle: purge after retention + orphan reconciliation.
        services.AddOptions<AttachmentRetentionOptions>()
            .Bind(configuration.GetSection(AttachmentRetentionOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<AttachmentRetentionOptions>, AttachmentRetentionOptionsValidator>();
        services.AddScoped<IAttachmentReaperStore, PostgresAttachmentReaperStore>();
        services.AddScoped<AttachmentObjectReaper>();
        AddWorker<AttachmentObjectReaperService>();

        // Identity: remove profile photo objects that no user references (replaced, removed or never committed).
        services.AddScoped<IAvatarReaperStore, PostgresAvatarReaperStore>();
        services.AddScoped<AvatarObjectReaper>();
        AddWorker<AvatarObjectReaperService>();

        // User-visible security activity feed: delete entries past the retention (default 90 days).
        services.AddOptions<SecurityActivityRetentionOptions>()
            .Bind(configuration.GetSection(SecurityActivityRetentionOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<SecurityActivityRetentionOptions>, SecurityActivityRetentionOptionsValidator>();
        services.AddScoped<SecurityActivityRetentionSweeper>();
        AddWorker<SecurityActivityRetentionService>();

        // Reporting snapshots: delete snapshots past the retention (default 400 days); the operator disables or tunes it.
        services.AddOptions<ReportingSnapshotRetentionOptions>()
            .Bind(configuration.GetSection(ReportingSnapshotRetentionOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<ReportingSnapshotRetentionOptions>, ReportingSnapshotRetentionOptionsValidator>();
        services.AddScoped<ReportingSnapshotRetentionSweeper>();
        AddWorker<ReportingSnapshotRetentionService>();

        // Analytics: compare the placement projection with the boards once a day; repair is off unless the operator turns it on.
        services.AddOptions<PlacementReconciliationOptions>()
            .Bind(configuration.GetSection(PlacementReconciliationOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<PlacementReconciliationOptions>, PlacementReconciliationOptionsValidator>();
        services.AddScoped<PlacementReconciler>();
        AddWorker<PlacementReconciliationService>();

        // Automation run history: finished runs of a live rule after 400 days, of a deleted rule after 90 days.
        services.AddOptions<AutomationHistoryRetentionOptions>()
            .Bind(configuration.GetSection(AutomationHistoryRetentionOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<AutomationHistoryRetentionOptions>, AutomationHistoryRetentionOptionsValidator>();
        services.AddScoped<AutomationHistoryRetentionSweeper>();
        AddWorker<AutomationHistoryRetentionService>();

        // Collaboration: Inbox entries read or done 180 days ago, any entry after 365 days.
        services.AddOptions<NotificationRetentionOptions>()
            .Bind(configuration.GetSection(NotificationRetentionOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<NotificationRetentionOptions>, NotificationRetentionOptionsValidator>();
        services.AddScoped<NotificationRetentionSweeper>();
        AddWorker<NotificationRetentionService>();

        // Governance: delete Board access-change rows past their 90-day retention (reads already hide them).
        services.AddOptions<ResourceAccessChangeRetentionOptions>()
            .Bind(configuration.GetSection(ResourceAccessChangeRetentionOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<ResourceAccessChangeRetentionOptions>, ResourceAccessChangeRetentionOptionsValidator>();
        services.AddScoped<ResourceAccessChangeRetentionSweeper>();
        AddWorker<ResourceAccessChangeRetentionService>();

        // Accounts: Pending invitations past their expiry become Expired, one Account at a time.
        services.AddOptions<AccountInvitationExpirySweepOptions>()
            .Bind(configuration.GetSection(AccountInvitationExpirySweepOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<AccountInvitationExpirySweepOptions>, AccountInvitationExpirySweepOptionsValidator>();
        services.AddScoped<AccountInvitationExpirySweeper>();
        AddWorker<AccountInvitationExpirySweepService>();

        // Workspaces: delete onboarding drafts past their 30-day expiry (reads already treat them as absent).
        services.AddOptions<OnboardingDraftSweepOptions>()
            .Bind(configuration.GetSection(OnboardingDraftSweepOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<OnboardingDraftSweepOptions>, OnboardingDraftSweepOptionsValidator>();
        services.AddScoped<OnboardingDraftSweeper>();
        AddWorker<OnboardingDraftSweepService>();

        // Workspaces: purge the data of workspaces deleted more than 30 days ago (restore is over by then).
        services.AddOptions<DeletedWorkspacePurgeOptions>()
            .Bind(configuration.GetSection(DeletedWorkspacePurgeOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<DeletedWorkspacePurgeOptions>, DeletedWorkspacePurgeOptionsValidator>();
        services.AddScoped<DeletedWorkspacePurger>();
        AddWorker<DeletedWorkspacePurgeService>();

        // Workspaces: purge the Spaces (departments) deleted more than 30 days ago (restore is over by then).
        services.AddOptions<DeletedSpacePurgeOptions>()
            .Bind(configuration.GetSection(DeletedSpacePurgeOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<DeletedSpacePurgeOptions>, DeletedSpacePurgeOptionsValidator>();
        services.AddScoped<DeletedSpacePurger>();
        AddWorker<DeletedSpacePurgeService>();

        // Work Management: purge the boards deleted more than 30 days ago (restore is over by then). Off by default.
        // Documents: pages trashed or deleted more than 30 days ago. Off by default.
        services.AddOptions<DeletedPagePurgeOptions>()
            .Bind(configuration.GetSection(DeletedPagePurgeOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<DeletedPagePurgeOptions>, DeletedPagePurgeOptionsValidator>();
        services.AddScoped<DeletedPagePurger>();
        AddWorker<DeletedPagePurgeService>();

        services.AddOptions<DeletedBoardPurgeOptions>()
            .Bind(configuration.GetSection(DeletedBoardPurgeOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<DeletedBoardPurgeOptions>, DeletedBoardPurgeOptionsValidator>();
        services.AddScoped<DeletedBoardPurger>();
        AddWorker<DeletedBoardPurgeService>();

        // Chat: purge the channels deleted more than 30 days ago (restore is over by then). Off by default.
        services.AddOptions<DeletedChatSpacePurgeOptions>()
            .Bind(configuration.GetSection(DeletedChatSpacePurgeOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<DeletedChatSpacePurgeOptions>, DeletedChatSpacePurgeOptionsValidator>();
        services.AddScoped<DeletedChatSpacePurger>();
        AddWorker<DeletedChatSpacePurgeService>();

        // Automation: start the scheduled rules whose occurrence came due.
        services.AddOptions<ScheduledRuleOptions>()
            .Bind(configuration.GetSection(ScheduledRuleOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<ScheduledRuleOptions>, ScheduledRuleOptionsValidator>();
        services.AddScoped<ScheduledRuleSweeper>();
        AddWorker<ScheduledRuleService>();

        // Automation: settle the provider runs that stopped before their outcome was kept.
        services.AddScoped<AutomationDispatchReconciler>();
        AddWorker<AutomationDispatchReconciliationService>();

        // Integrations: renew the OAuth access tokens that expire within the window, before the provider stops accepting them.
        services.AddOptions<IntegrationTokenRefreshOptions>()
            .Bind(configuration.GetSection(IntegrationTokenRefreshOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<IntegrationTokenRefreshOptions>, IntegrationTokenRefreshOptionsValidator>();
        services.AddScoped<IntegrationTokenRefreshSweeper>();
        AddWorker<IntegrationTokenRefreshService>();

        // Integrations: item edits are sent to the GitHub issues they mirror.
        services.AddScoped<RepositoryIssuePushSweeper>();
        AddWorker<RepositoryIssuePushService>();

        // Integrations: send again the webhook deliveries whose receiver's Retry-After wait has ended.
        services.AddOptions<IntegrationWebhookRetryOptions>()
            .Bind(configuration.GetSection(IntegrationWebhookRetryOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<IntegrationWebhookRetryOptions>, IntegrationWebhookRetryOptionsValidator>();
        services.AddScoped<IntegrationWebhookRetrySweeper>();
        AddWorker<IntegrationWebhookRetryService>();

        // Collaboration: tell assignees about Items due tomorrow and overdue Items, once per Item and due day.
        services.AddOptions<DueDateNotificationOptions>()
            .Bind(configuration.GetSection(DueDateNotificationOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<DueDateNotificationOptions>, DueDateNotificationOptionsValidator>();
        services.AddScoped<DueDateNotificationSweeper>();
        AddWorker<DueDateNotificationService>();

        // Documents: capture an automatic version of a page whose editing went quiet for five minutes.
        services.AddOptions<PageQuietVersionSweepOptions>()
            .Bind(configuration.GetSection(PageQuietVersionSweepOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<PageQuietVersionSweepOptions>, PageQuietVersionSweepOptionsValidator>();
        services.AddScoped<PageQuietVersionSweeper>();
        AddWorker<PageQuietVersionSweepService>();

        // Work Management: run queued board file imports and exports, and remove expired export files.
        services.AddScoped<BoardTransferRunner>();
        AddWorker<BoardTransferService>();

        // Analytics: build the queued dashboard file exports and remove expired export files.
        services.AddScoped<DashboardExportRunner>();
        AddWorker<DashboardExportService>();

        // Chat: apply each Workspace's retention rule (Chat.Retention.Apply) and build the exports of a person's chat data.
        services.AddOptions<ChatRetentionOptions>()
            .Bind(configuration.GetSection(ChatRetentionOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<ChatRetentionOptions>, ChatRetentionOptionsValidator>();
        services.AddScoped<Notrelix.Application.Features.Chat.Audit.Services.IChatSystemAudit, ChatSystemAudit>();
        services.AddScoped<Notrelix.Application.Features.Chat.Retention.Services.ChatRetentionApplier>();
        services.AddScoped<ChatRetentionRunner>();
        AddWorker<ChatRetentionService>();
        // Chat calls: end calls that rang out or stayed empty (Chat.Calls.Sweep).
        services.AddOptions<ChatCallSweepOptions>()
            .Bind(configuration.GetSection(ChatCallSweepOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<ChatCallSweepOptions>, ChatCallSweepOptionsValidator>();
        services.AddScoped<ChatCallSweepRunner>();
        AddWorker<ChatCallSweepService>();
        services.AddScoped<Notrelix.Application.Features.Chat.Exports.ChatExportBuilder>();
        services.AddScoped<ChatExportRunner>();
        AddWorker<ChatExportService>();
        services.AddOptions<ChatDigestOptions>()
            .Bind(configuration.GetSection(ChatDigestOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<ChatDigestOptions>, ChatDigestOptionsValidator>();
        services.AddScoped<Notrelix.Infrastructure.Notifications.ChatDigest.ChatDigestComposer>();
        services.AddScoped<ChatDigestRunner>();
        AddWorker<ChatDigestService>();
        // Collaboration: email each new notification whose email cell is on.
        services.AddOptions<NotificationEmailOptions>()
            .Bind(configuration.GetSection(NotificationEmailOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<NotificationEmailOptions>, NotificationEmailOptionsValidator>();
        services.AddScoped<Notrelix.Infrastructure.Notifications.NotificationEmail.NotificationQuietHoursGate>();
        services.AddScoped<Notrelix.Infrastructure.Notifications.NotificationEmail.NotificationEmailComposer>();
        services.AddScoped<NotificationEmailRunner>();
        AddWorker<NotificationEmailService>();
        // Collaboration: the daily notification digest for people who turned it on.
        services.AddOptions<NotificationDigestOptions>()
            .Bind(configuration.GetSection(NotificationDigestOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<NotificationDigestOptions>, NotificationDigestOptionsValidator>();
        services.AddScoped<Notrelix.Infrastructure.Notifications.NotificationEmail.NotificationDigestComposer>();
        services.AddScoped<NotificationDigestRunner>();
        AddWorker<NotificationDigestService>();

        return services;
    }
}

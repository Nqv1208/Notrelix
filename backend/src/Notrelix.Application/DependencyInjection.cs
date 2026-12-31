using System.Reflection;
using Microsoft.Extensions.Options;
using Notrelix.Application.Common.Behaviors;
using Notrelix.Application.Common.Diagnostics;
using Notrelix.Application.Features.Accounts.Members;
using Notrelix.Application.Features.Governance.Authorization;
using Notrelix.Application.Features.Accounts.Provisioning;
using Notrelix.Application.Features.Accounts.Public.Domains;
using Notrelix.Application.Features.Accounts.Public.Membership;
using Notrelix.Application.Features.Accounts.Public.PersonalAccountProvisioning;
using Notrelix.Application.Features.WorkManagement.BoardItems.Services;
using Notrelix.Application.Features.WorkManagement.Public.ItemMovement;
using Notrelix.Application.Features.WorkManagement.Public.ItemPlacement;
using Notrelix.Application.Common.Integrations.N8n;
using Notrelix.Application.Features.Automation.Executions.Services;
using Notrelix.Application.Features.Billing.Capacity;
using Notrelix.Application.Features.Billing.Entitlements.Services;
using Notrelix.Application.Features.Billing.Public.Capacity;
using Notrelix.Application.Features.Billing.Public.Facts;
using Notrelix.Application.Features.Identity.Public.Queries;
using Notrelix.Application.Features.Identity.Users.Services;
using Notrelix.Application.Features.Identity.Mfa.Abstractions;
using Notrelix.Application.Features.Identity.Mfa.Services;
using Notrelix.Application.Features.Identity.Security.Abstractions;
using Notrelix.Application.Features.Identity.Security.Services;
using Notrelix.Application.Features.Identity.Verification.Abstractions;
using Notrelix.Application.Features.Identity.Verification.Services;
using Notrelix.Application.Common.Requests.Execution;

namespace Microsoft.Extensions.DependencyInjection;

public static class DependencyInjection
{
    public static void AddApplicationServices(this IHostApplicationBuilder builder)
    {
        var services = builder.Services;
        var assembly = Assembly.GetExecutingAssembly();

        // MediatR
        services.AddMediatR(cfg =>
            cfg.RegisterServicesFromAssembly(assembly));
        services.AddSingleton<IRequestDescriptorRegistry>(
            RequestDescriptorRegistry.Create(assembly));

        // MediatR Pipeline Behaviors (outermost -> innermost)
        // Outer zone: pre-DB
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(ExceptionMappingBehavior<,>));
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(ApplicationTracingBehavior<,>));
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(RequestContractBehavior<,>));
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(ExecutionContextBehavior<,>));
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(DataSessionBehavior<,>));
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(AccessControlBehavior<,>));
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(IdempotencyBehavior<,>));

        // FluentValidation - auto register all validators
        services.AddValidatorsFromAssembly(assembly);

        services.AddSingleton<PipelineMetrics>();
        services.AddSingleton<IAccessPolicyEvaluator, AccessPolicyEngine>();
        services.AddSingleton<IN8nSignatureService, N8nSignatureService>();
        services.AddScoped<Notrelix.Application.Features.Automation.Events.N8nAutomationRuleEvaluator>();
        services.AddOptions<Notrelix.Application.Features.Automation.AutomationGuardOptions>()
            .Bind(builder.Configuration.GetSection(
                Notrelix.Application.Features.Automation.AutomationGuardOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<
            IValidateOptions<Notrelix.Application.Features.Automation.AutomationGuardOptions>,
            Notrelix.Application.Features.Automation.AutomationGuardOptionsValidator>();


        // Execution context (scoped per request)
        services.AddScoped<IExecutionContextAccessor, Notrelix.Application.Common.Context.ExecutionContext>();
        services.AddScoped<IExecutionContextReader>(sp => sp.GetRequiredService<IExecutionContextAccessor>());

        // Idempotency services
        services.AddOptions<IdempotencyOptions>()
            .Bind(builder.Configuration.GetSection(IdempotencyOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<IdempotencyOptions>, IdempotencyOptionsValidator>();
        services.AddSingleton<IIdempotencyRequestFingerprint, JsonIdempotencyRequestFingerprint>();
        services.AddSingleton<IIdempotencyReplayPolicy, DefaultIdempotencyReplayPolicy>();
        services.AddScoped<IdempotencyPartitionFactory>();

        // Per-request compensation for external effects (object storage) that cannot join the DB transaction.
        services.AddScoped<IRequestRollbackCompensations, RequestRollbackCompensations>();

        // Attachment upload policy (size cap, per-item cap, blocked types): validated at startup.
        services.AddOptions<Notrelix.Application.Features.Collaboration.Attachments.AttachmentUploadOptions>()
            .Bind(builder.Configuration.GetSection(
                Notrelix.Application.Features.Collaboration.Attachments.AttachmentUploadOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<
            IValidateOptions<Notrelix.Application.Features.Collaboration.Attachments.AttachmentUploadOptions>,
            Notrelix.Application.Features.Collaboration.Attachments.AttachmentUploadOptionsValidator>();

        // Voice message limits: the length and the byte ceiling per second.
        services.AddOptions<Notrelix.Application.Features.Chat.Voice.ChatVoiceOptions>()
            .Bind(builder.Configuration.GetSection(Notrelix.Application.Features.Chat.Voice.ChatVoiceOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<Notrelix.Application.Features.Chat.Voice.ChatVoiceOptions>,
            Notrelix.Application.Features.Chat.Voice.ChatVoiceOptionsValidator>();

        // Chat calls (SPEC-CHAT-MEDIA-CALLS section 8): the caps, timers and region of the media plane.
        services.AddOptions<Notrelix.Application.Features.Chat.Calls.ChatCallOptions>()
            .Bind(builder.Configuration.GetSection(Notrelix.Application.Features.Chat.Calls.ChatCallOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<Notrelix.Application.Features.Chat.Calls.ChatCallOptions>,
            Notrelix.Application.Features.Chat.Calls.ChatCallOptionsValidator>();
        services.AddScoped<Notrelix.Application.Features.Chat.Calls.Services.ChatCallEnding>();
        services.AddScoped<Notrelix.Application.Features.Chat.Calls.Services.ChatCallRevocation>();
        services.AddScoped<Notrelix.Application.Features.Chat.Calls.Services.ChatCallPermissionRefresh>();
        services.AddScoped<Notrelix.Application.Features.Chat.Calls.Services.ChatCallMediaEventApplier>();
        services.AddScoped<Notrelix.Application.Features.Chat.Calls.Services.ChatCallSweeper>();

        // Chat rate limits: per person and per space, on the shared limiter store.
        services.AddOptions<Notrelix.Application.Features.Chat.RateLimits.ChatRateLimitOptions>()
            .Bind(builder.Configuration.GetSection(Notrelix.Application.Features.Chat.RateLimits.ChatRateLimitOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<
            IValidateOptions<Notrelix.Application.Features.Chat.RateLimits.ChatRateLimitOptions>,
            Notrelix.Application.Features.Chat.RateLimits.ChatRateLimitOptionsValidator>();
        services.AddScoped<
            Notrelix.Application.Features.Chat.RateLimits.IChatRateLimiter,
            Notrelix.Application.Features.Chat.RateLimits.ChatRateLimiter>();

        // Collaboration write limits: one person in one Workspace, on the shared limiter store.
        services.AddOptions<Notrelix.Application.Features.Collaboration.RateLimits.CollaborationRateLimitOptions>()
            .Bind(builder.Configuration.GetSection(Notrelix.Application.Features.Collaboration.RateLimits.CollaborationRateLimitOptions.SectionName));
        services.AddScoped<
            Notrelix.Application.Features.Collaboration.RateLimits.ICollaborationRateLimiter,
            Notrelix.Application.Features.Collaboration.RateLimits.CollaborationRateLimiter>();

        // Invitation email limits: per workspace and per inviter, on the shared limiter store.
        services.AddOptions<Notrelix.Application.Features.Workspaces.Invitations.Services.InvitationRateLimitOptions>()
            .Bind(builder.Configuration.GetSection(Notrelix.Application.Features.Workspaces.Invitations.Services.InvitationRateLimitOptions.SectionName));
        services.AddScoped<
            Notrelix.Application.Features.Workspaces.Invitations.Services.IInvitationRateLimiter,
            Notrelix.Application.Features.Workspaces.Invitations.Services.InvitationRateLimiter>();

        // Scoped execution context: one instance is exposed as both the read and
        // the write contract so the transport can bind the key and the pipeline
        // can require it.
        services.AddScoped<IIdempotencyExecutionContext, IdempotencyExecutionContext>();
        services.AddScoped<IIdempotencyExecutionContextWriter>(sp =>
            (IIdempotencyExecutionContextWriter)sp.GetRequiredService<IIdempotencyExecutionContext>());

        services.AddScoped<Notrelix.Application.Features.Workspaces.Public.Members.IWorkspaceMemberFacts, Notrelix.Application.Features.Workspaces.Members.Services.WorkspaceMemberFacts>();
        services.AddScoped<Notrelix.Application.Features.Workspaces.Public.Teams.ITeamMembershipFacts, Notrelix.Application.Features.Workspaces.Teams.Services.TeamMembershipFacts>();
        services.AddScoped<Notrelix.Application.Features.Governance.Roles.CustomRoleChangeRecorder>();
        services.AddScoped<Notrelix.Application.Features.Governance.Public.Roles.ICustomRoleHolderFacts, Notrelix.Application.Features.Governance.Roles.CustomRoleHolderFacts>();
        services.AddScoped<Notrelix.Application.Features.Chat.Messages.Services.ChatSystemMessages>();
        services.AddScoped<Notrelix.Application.Features.Chat.Audit.Services.ChatAuditFacts>();
        services.AddScoped<Notrelix.Application.Features.Analytics.Dashboards.Services.DashboardWidgetFigures>();
        services.AddScoped<Notrelix.Application.Features.Analytics.Reports.Composed.ComposedReportComposer>();
        // The export opens the dashboard exactly as the screen does, so it takes the handler itself.
        services.AddScoped<Notrelix.Application.Features.Analytics.Dashboards.Queries.GetDashboard.DashboardOpener>();
        services.AddScoped<Notrelix.Application.Features.Analytics.Dashboards.Queries.GetDashboard.GetDashboardQueryHandler>();
        services.AddScoped<Notrelix.Application.Features.Chat.Links.Services.ChatResourceViews>();
        services.AddScoped<Notrelix.Application.Features.Chat.Members.Services.ChatWorkspaceExit>();
        services.AddSingleton<Notrelix.Application.Common.Realtime.Gateway.IRealtimePresenceRegistry, Notrelix.Application.Common.Realtime.Gateway.RealtimePresenceRegistry>();
        services.AddScoped<Notrelix.Application.Features.Chat.Notifications.Services.ChatNotificationHandoff>();
        services.AddScoped<Notrelix.Application.Features.Chat.Public.SpaceViewFacts.IChatSpaceViewFacts, Notrelix.Application.Features.Chat.Notifications.Services.ChatSpaceViewFacts>();
        services.AddScoped<Notrelix.Application.Features.Chat.Public.Digest.IChatDigestFacts, Notrelix.Application.Features.Chat.Notifications.Services.ChatDigestFacts>();
        services.AddScoped<Notrelix.Application.Common.Realtime.IAccessChangeSignal, Notrelix.Application.Common.Realtime.AccessChangeSignal>();
        services.AddScoped<Notrelix.Application.Features.WorkManagement.Public.BoardRealtime.IBoardRealtimeNotifier, Notrelix.Application.Features.WorkManagement.Realtime.BoardRealtimeNotifier>();
        // Integration event collector (scoped per request)
        services.AddScoped<IIntegrationEventCollector, IntegrationEventCollector>();
        services.AddSingleton<Notrelix.Application.Features.WorkManagement.Ordering.WorkOrderingMetrics>();
        services.AddScoped<Notrelix.Application.Features.WorkManagement.Ordering.WorkPlacementResolver>();
        services.AddScoped<Notrelix.Application.Features.WorkManagement.Ordering.WorkOrderingRebalancer>();
        foreach (var mapper in assembly.GetTypes().Where(type => type is { IsAbstract: false, IsClass: true }))
        {
            foreach (var contract in mapper.GetInterfaces().Where(type =>
                         type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IRealtimeChangeMapper<,>)))
            {
                services.AddScoped(contract, mapper);
            }
        }

        // Auth session issuer
        services.AddScoped<IAuthSessionIssuer, AuthSessionIssuer>();
        services.AddScoped<IEmailVerificationTokenIssuer, EmailVerificationTokenIssuer>();

        // Identity security: canonical step-up verification + shared MFA code verification
        services.AddScoped<ISecurityStepUpService, SecurityStepUpService>();
        services.AddScoped<IMfaCodeVerifier, MfaCodeVerifier>();

        // Accounts-owned onboarding provisioning (spec 5.2)
        services.AddScoped<IAccountProvisioningActions, AccountProvisioningService>();

        // Producer-owned public semantic facts (real consumers only)
        services.AddScoped<IIdentityUserFacts, IdentityUserFactsProvider>();
        services.AddScoped<Notrelix.Application.Features.Identity.Registration.Services.RegistrationScope>();
        services.AddScoped<Notrelix.Application.Features.Identity.Auth.Services.CredentialScope>();
        services.AddScoped<Notrelix.Application.Features.Identity.Public.DefaultWorkspace.IIdentityDefaultWorkspace,
            Notrelix.Application.Features.Identity.Profiles.Services.IdentityDefaultWorkspaceProvider>();
        services.AddScoped<Notrelix.Application.Features.Identity.Security.Abstractions.ISecurityNotice,
            Notrelix.Application.Features.Identity.Security.Services.SecurityNoticeService>();
        services.AddScoped<Notrelix.Application.Features.Identity.Public.ApiTokens.IIdentityApiTokens,
            Notrelix.Application.Features.Identity.ApiTokens.Services.IdentityApiTokensProvider>();
        services.AddScoped<Notrelix.Application.Features.Accounts.Scim.Services.ScimScope>();
        services.AddScoped<Notrelix.Application.Features.Identity.Public.Access.IIdentityUserAccess,
            Notrelix.Application.Features.Identity.Users.Services.IdentityUserAccessProvider>();
        services.AddScoped<IAccountMembershipFacts, AccountMembershipFactsProvider>();
        services.AddScoped<IAccountDomainFacts, AccountDomainFactsProvider>();
        services.AddScoped<Notrelix.Application.Features.Accounts.Public.Security.IAccountSecurityPolicyFacts,
            Notrelix.Application.Features.Accounts.Security.AccountSecurityPolicyFactsProvider>();
        services.AddScoped<Notrelix.Application.Features.Accounts.Public.Sso.IAccountSsoFacts,
            Notrelix.Application.Features.Accounts.Sso.AccountSsoFactsProvider>();
        services.AddScoped<Notrelix.Application.Features.Accounts.Sso.SsoDomainClaims>();
        services.AddScoped<Notrelix.Application.Features.Accounts.Audit.AccountAdminChangeLog>();
        services.AddScoped<Notrelix.Application.Features.Accounts.Public.Domains.IAccountDomainAutoJoin,
            Notrelix.Application.Features.Accounts.Admin.AccountDomainAutoJoin>();
        services.AddScoped<Notrelix.Application.Features.Workspaces.Public.Lifecycle.IAccountWorkspaceFacts,
            Notrelix.Application.Features.Workspaces.AccountWorkspaceFactsProvider>();
        services.AddScoped<Notrelix.Application.Features.Identity.Sso.SsoPendingWrites>();
        services.AddScoped<Notrelix.Application.Features.Workspaces.Public.Members.IMemberEmailDisclosure,
            Notrelix.Application.Features.Workspaces.Members.Services.MemberEmailDisclosure>();

        // Producer-owned public target actions (Accounts membership mutation)
        services.AddScoped<IAccountMembershipActions, AccountMembershipActions>();

        services.AddScoped<Notrelix.Application.Features.Workspaces.Invitations.Services.InvitationInitialEntries>();
        services.AddScoped<Notrelix.Application.Features.Workspaces.Invitations.Services.InvitationAcceptanceService>();
        services.AddScoped<Notrelix.Application.Features.Workspaces.Invitations.Services.InvitationTokenScope>();
        services.AddScoped<Notrelix.Application.Features.Workspaces.Invitations.Services.InviteeInvitations>();
        services.AddScoped<Notrelix.Application.Features.Identity.Public.InvitedRegistration.IInvitedUserRegistrationActions,
            Notrelix.Application.Features.Identity.Registration.Services.InvitedUserRegistrationActions>();

        // Producer-owned public target actions (WorkManagement item mutations)
        services.AddScoped<MoveBoardItemUseCase>();
        services.AddScoped<ApplyCalendarChangeUseCase>();
        services.AddScoped<Notrelix.Application.Features.Integrations.Repositories.Sync.RepositoryIssueSync>();
        services.AddScoped<IWorkItemActions, WorkItemActions>();
        services.AddScoped<Notrelix.Application.Features.WorkManagement.Public.IssueMirror.IWorkIssueMirror, WorkIssueMirror>();
        services.AddScoped<IWorkItemActionAuthorizer, WorkItemActionAuthorizer>();
        services.AddScoped<IBoardItemTargetAuthorizer, BoardItemTargetAuthorizer>();
        services.AddScoped<IBoardItemSummaryBuilder, BoardItemSummaryBuilder>();
        services.AddScoped<Notrelix.Application.Features.WorkManagement.Transfer.BoardExportBuilder>();
        services.AddScoped<Notrelix.Application.Features.WorkManagement.Transfer.ImportPeopleDirectory>();
        services.AddScoped<Notrelix.Application.Features.Workspaces.Invitations.Services.IInvitationManageAuthorizer,
            Notrelix.Application.Features.Workspaces.Invitations.Services.InvitationManageAuthorizer>();
        services.AddScoped<Notrelix.Application.Features.Accounts.Security.IAccountSecurityManageAuthorizer,
            Notrelix.Application.Features.Accounts.Security.AccountSecurityManageAuthorizer>();
        services.AddScoped<Notrelix.Application.Features.Chat.Mentions.Services.IBroadcastAuthorizer,
            Notrelix.Application.Features.Chat.Mentions.Services.BroadcastAuthorizer>();
        services.AddScoped<Notrelix.Application.Features.Workspaces.Spaces.Services.ISpaceTargetAuthorizer,
            Notrelix.Application.Features.Workspaces.Spaces.Services.SpaceTargetAuthorizer>();
        services.AddScoped<Notrelix.Application.Features.Workspaces.Spaces.Services.ISpaceContentReader,
            Notrelix.Application.Features.Workspaces.Spaces.Services.SpaceContentReader>();
        services.AddScoped<Notrelix.Application.Features.Workspaces.Spaces.Services.ISpaceReachReader,
            Notrelix.Application.Features.Workspaces.Spaces.Services.SpaceReachReader>();
        services.AddScoped<Notrelix.Application.Features.WorkManagement.Boards.Services.BoardAccessChangeLog>();
        services.AddScoped<Notrelix.Application.Features.WorkManagement.Forms.Services.PublicFormScope>();
        services.AddScoped<Notrelix.Application.Features.Documents.Pages.Services.PublicPageScope>();
        services.AddScoped<Notrelix.Application.Features.WorkManagement.Boards.Services.IBoardSpacePlacement,
            Notrelix.Application.Features.WorkManagement.Boards.Services.BoardSpacePlacement>();
        services.AddScoped<Notrelix.Application.Features.Documents.Pages.Services.IPageSpacePlacement,
            Notrelix.Application.Features.Documents.Pages.Services.PageSpacePlacement>();
        services.AddScoped<Notrelix.Application.Features.Documents.Pages.Services.IPageSubtreeAuthorizer,
            Notrelix.Application.Features.Documents.Pages.Services.PageSubtreeAuthorizer>();
        services.AddScoped<Notrelix.Application.Features.Collaboration.Comments.Services.ICommentTargetAccess,
            Notrelix.Application.Features.Collaboration.Comments.Services.CommentTargetAccess>();
        services.AddScoped<Notrelix.Application.Features.Collaboration.Comments.Services.ICollaborationTargetAvailability,
            Notrelix.Application.Features.Collaboration.Comments.Services.CollaborationTargetAvailability>();
        services.AddScoped<Notrelix.Application.Features.Collaboration.Public.Attachments.IChatMessageAttachments,
            Notrelix.Application.Features.Collaboration.Attachments.Services.ChatMessageAttachments>();
        services.AddScoped<Notrelix.Application.Features.Collaboration.Public.Attachments.IChatMessageAttachmentTransfers,
            Notrelix.Application.Features.Collaboration.Attachments.Services.ChatMessageAttachmentTransfers>();
        services.AddScoped<Notrelix.Application.Features.Documents.Public.PageViewAccess.IPageViewAccess,
            Notrelix.Application.Features.Documents.Pages.Services.PageViewAccess>();
        services.AddScoped<Notrelix.Application.Features.Documents.Pages.Services.IPageEditAccess,
            Notrelix.Application.Features.Documents.Pages.Services.PageEditAccess>();
        services.AddScoped<Notrelix.Application.Features.Documents.Collab.Services.CollabAccessResolver>();
        services.AddScoped<Notrelix.Application.Features.Documents.Collab.Services.CollabStateLoader>();
        services.AddScoped<Notrelix.Application.Features.Documents.Collab.Services.LivePageRows>();
        services.AddScoped<Notrelix.Application.Features.Documents.Versions.Services.IPageVersionRecorder,
            Notrelix.Application.Features.Documents.Versions.Services.PageVersionRecorder>();
        services.AddScoped<Notrelix.Application.Features.Governance.Public.Access.IResourceAccessSummary,
            Notrelix.Application.Features.Governance.Authorization.ResourceAccessSummaryService>();
        services.AddScoped<Notrelix.Application.Features.Governance.Public.Access.IBoardSharingSummary>(sp =>
            (Notrelix.Application.Features.Governance.Authorization.ResourceAccessSummaryService)
            sp.GetRequiredService<Notrelix.Application.Features.Governance.Public.Access.IResourceAccessSummary>());
        services.AddScoped<Notrelix.Application.Features.Governance.Public.Access.IResourceAccessChangeRecorder,
            Notrelix.Application.Features.Governance.AccessChanges.ResourceAccessChangeRecorder>();

        // Producer-owned public projection source (WorkManagement placement facts)
        services.AddScoped<IWorkItemProjectionSource, WorkItemProjectionSourceService>();

        // Platform operator console: the operator's use cases are plain services, not pipeline requests.
        // They run only on operator routes under the operator database login, after the operator's own
        // authentication; the tenant pipeline (execution context, tenant data session, tenant authorization)
        // never carries them.
        services.AddScoped<Notrelix.Application.Features.Operators.Public.Audit.IOperatorAuditTrail,
            Notrelix.Application.Features.Operators.Audit.OperatorAuditTrail>();
        services.AddScoped<Notrelix.Application.Features.Operators.Public.Audit.IOperatorOperationLedger,
            Notrelix.Application.Features.Operators.Audit.OperatorOperationLedger>();
        services.AddScoped<Notrelix.Application.Features.Operators.Public.Audit.IOperatorChangeCommit,
            Notrelix.Application.Features.Operators.Audit.OperatorChangeCommit>();
        services.AddScoped<Notrelix.Application.Features.Operators.Auth.OperatorSignInService>();
        services.AddScoped<Notrelix.Application.Features.Operators.Audit.OperatorAuditReader>();
        services.AddScoped<Notrelix.Application.Features.Accounts.Operator.OperatorAccountService>();
        services.AddScoped<Notrelix.Application.Features.Billing.Operator.OperatorPlanCatalogService>();
        services.AddScoped<Notrelix.Application.Features.Billing.Operator.OperatorAccountBillingService>();
        services.AddScoped<Notrelix.Application.Features.Billing.Operator.OperatorUsageService>();
        services.AddScoped<Notrelix.Application.Features.Billing.Operator.OperatorInvoiceService>();
        services.AddScoped<Notrelix.Application.Features.Billing.Operator.OperatorSalesRequestService>();

        // Producer-owned public capability surface (Billing)
        services.AddScoped<IBillingCapabilityFacts, BillingCapabilityFactsProvider>();
        services.AddScoped<Notrelix.Application.Features.Billing.Plans.BillingPlanCatalogReader>();
        services.AddScoped<Notrelix.Application.Features.Billing.Plans.BillingPlanResolver>();
        services.AddScoped<Notrelix.Application.Features.Billing.Plans.BillingOverdueReader>();
        services.AddScoped<Notrelix.Application.Features.Billing.Invoices.InvoicePaymentReader>();
        services.AddScoped<Notrelix.Application.Features.Billing.Subscriptions.BillingStandingReader>();
        services.AddScoped<Notrelix.Application.Features.Billing.Subscriptions.BillingManagerReader>();
        services.AddScoped<Notrelix.Application.Features.Billing.Provider.BillingCustomerProvisioner>();
        services.AddScoped<Notrelix.Application.Features.Billing.Webhooks.BillingWebhookReceiptRecorder>();
        services.AddScoped<Notrelix.Application.Features.Automation.Public.RunOutcomes.IAutomationRunFacts,
            Notrelix.Application.Features.Automation.Executions.Services.AutomationRunFactsService>();
        services.AddScoped<Notrelix.Application.Features.Documents.Public.PageActivity.IPageActivityFacts,
            Notrelix.Application.Features.Documents.Pages.Services.PageActivityFactsService>();
        services.AddScoped<Notrelix.Application.Features.Integrations.Public.SyncOutcomes.IConnectionSyncFacts,
            Notrelix.Application.Features.Integrations.Connections.Services.ConnectionSyncFactsService>();
        services.AddScoped<Notrelix.Application.Features.WorkManagement.Public.Reports.IWorkReportFacts,
            Notrelix.Application.Features.WorkManagement.BoardItems.Services.WorkReportFactsService>();
        services.AddScoped<Notrelix.Application.Features.Workspaces.Public.SpaceSubtree.ISpaceSubtreeFacts,
            Notrelix.Application.Features.Workspaces.Spaces.Services.SpaceSubtreeFacts>();
        services.AddScoped<Notrelix.Application.Features.Workspaces.Public.Settings.IWorkspaceTimeZoneFacts,
            Notrelix.Application.Features.Workspaces.Settings.Services.WorkspaceTimeZoneFacts>();
        services.AddScoped<BillingLimitResolver>(); services.AddScoped<Notrelix.Application.Features.Billing.Subscriptions.Queries.PreviewSubscriptionEnd.SubscriptionEndItemsReader>();
        services.AddScoped<Notrelix.Application.Features.Billing.Public.Seats.IBillingSeatGate, BillingSeatGate>();
        services.AddScoped<Notrelix.Application.Features.Billing.Public.Storage.IBillingStorageGate, BillingStorageGate>();

        // Producer-owned public capacity action (Billing hard-quota consume/release)
        services.AddScoped<IBillingCapacityActions, BillingCapacityActions>();

        // Automation-owned dispatch use cases (process progression)
        services.AddScoped<N8nDispatchUseCase>();
        services.AddScoped<global::Notrelix.Application.Features.Automation.Rules.Services.AutomationExecutorAuthority>();
        services.AddScoped<global::Notrelix.Application.Features.Automation.Rules.Services.AutomationExecutorLifecycle>();
        services.AddScoped<global::Notrelix.Application.Features.Automation.Rules.Services.AutomationBoardLifecycle>();
        services.AddScoped<global::Notrelix.Application.Features.Automation.Rules.Services.AutomationRuleStanding>();
        services.AddScoped<global::Notrelix.Application.Features.Automation.Rules.Services.AutomationRunnerAccess>();
        services.AddScoped<global::Notrelix.Application.Features.Automation.Realtime.AutomationExecutionRealtime>();
        services.AddScoped<
            global::Notrelix.Application.Features.Automation.Executions.Services.AutomationMoveItemUseCase>();

        // Integrations execution principal: an integration runs as the person who connected it (UC-INT-H07)
        services.AddScoped<
            Notrelix.Application.Features.Integrations.Execution.IIntegrationExecutionPrincipal,
            Notrelix.Application.Features.Integrations.Execution.IntegrationExecutionPrincipal>();

        // Integrations-owned calendar webhook processing seam (provider-neutral
        // processing under the derived tenant — Wave E of TAC v2.6 closure).
        services.AddScoped<
            Notrelix.Application.Features.Integrations.Calendar.Processing.ICalendarWebhookProcessingUseCase,
            Notrelix.Application.Features.Integrations.Calendar.Processing.CalendarWebhookProcessingUseCase>();
        services.AddScoped<Notrelix.Application.Features.Integrations.Calendar.Processing.CalendarSyncUseCase>();

        // AutoMapper
        services.AddAutoMapper(cfg => cfg.AddMaps(assembly), assembly);
    }
}

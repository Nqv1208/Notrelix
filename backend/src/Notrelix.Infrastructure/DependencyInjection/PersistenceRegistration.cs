using Notrelix.Application.Features.Accounts.Abstractions;
using Notrelix.Infrastructure.Observability;
using Notrelix.Infrastructure.Identity.Profiles;
using Notrelix.Application.Features.Accounts.Members;
using Notrelix.Application.Features.Identity.Abstractions;
using Notrelix.Infrastructure.Data.Audit;
using Notrelix.Application.Features.WorkManagement.Abstractions;
using Notrelix.Application.Features.Documents.Abstractions;
using Notrelix.Application.Features.Collaboration.Abstractions;
using Notrelix.Application.Features.Chat.Abstractions;
using Notrelix.Application.Features.Automation.Abstractions;
using Notrelix.Application.Features.Governance.Abstractions;
using Notrelix.Application.Features.Integrations.Abstractions;
using Notrelix.Application.Features.Billing.Abstractions;
using Notrelix.Application.Features.Analytics.Abstractions;
using Notrelix.Application.Features.Workspaces.Abstractions;
using Notrelix.Application.Features.Workspaces.Members.Services;
using Notrelix.Infrastructure.Services;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Data.Authz;
using Notrelix.Infrastructure.Data.Abstractions;
using Notrelix.Infrastructure.Data.Interceptors;
using Notrelix.Infrastructure.Data.Rls;
using Notrelix.Infrastructure.Events;
using Notrelix.Infrastructure.Options;

namespace Notrelix.Infrastructure;

/// <summary>
/// EF Core, PostgreSQL, interceptors, outbox persistence and seed options.
/// Single ApplicationDbContext maps all bounded-context interfaces.
/// </summary>
public static class PersistenceRegistration
{
    internal static void ConfigureNpgsql(DbContextOptionsBuilder options, string? connectionString) =>
        options.UseNpgsql(connectionString, npg =>
        {
            npg.MigrationsAssembly(typeof(ApplicationDbContext).Assembly.FullName);
            npg.MigrationsHistoryTable("__EFMigrationsHistory", DbSchemas.Ops);
        }).UseSnakeCaseNamingConvention();

    public static IServiceCollection AddPersistence(
        this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<SeedDataOptions>()
            .Bind(configuration.GetSection("SeedData"))
            .Validate(o => o.Profile is SeedProfile.Small or SeedProfile.Medium or SeedProfile.Large,
                "SeedData:Profile must be Small, Medium, or Large.")
            .ValidateOnStart();

        services.AddOptions<DatabaseOptions>()
            .Bind(configuration.GetSection("Database"))
            .ValidateOnStart();

        services.AddOptions<RlsOptions>()
            .Bind(configuration.GetSection("Rls"))
            .ValidateOnStart();

        services.AddSingleton<IValidateOptions<RlsOptions>, RlsOptionsValidator>();

        // Interceptors (resolved inside AddDbContext below).
        services.AddScoped<AuditableEntityInterceptor>();
        services.AddScoped<InboxRealtimeInterceptor>();
        services.AddScoped<PageRealtimeInterceptor>();
        services.AddScoped<DomainEventInterceptor>();

        // The application login (ConnectionStrings:NotrelixDb) serves requests; the background login
        // (ConnectionStrings:NotrelixWorkerDb) is used by every scope that was switched to the worker
        // principal (dispatchers, deduplication, consumers, sweeps). Unset, the worker string falls back to
        // the application one.
        var connectionStrings = DatabaseConnectionStrings.FromConfiguration(configuration);
        services.AddSingleton(connectionStrings);
        services.AddScoped<DatabasePrincipal>();

        // Single unified ApplicationDbContext
        services.AddDbContext<ApplicationDbContext>((sp, options) =>
        {
            options.AddInterceptors(sp.GetRequiredService<AuditableEntityInterceptor>());
            // Ahead of the domain event interceptor, which writes what they enroll to the outbox in the same save.
            options.AddInterceptors(sp.GetRequiredService<InboxRealtimeInterceptor>());
            options.AddInterceptors(sp.GetRequiredService<PageRealtimeInterceptor>());
            options.AddInterceptors(sp.GetRequiredService<DomainEventInterceptor>());
            ConfigureNpgsql(options, sp.GetRequiredService<DatabasePrincipal>().ResolveConnectionString());
        });

        // Owner connection (migrate, rls-apply, seed). Falls back to the runtime connection string
        // while ConnectionStrings:NotrelixMigrationDb is unset.
        services.AddScoped<OwnerDbContextProvider>();

        // Refuses (or warns about) a serving connection that row-level security cannot constrain.
        services.AddSingleton<StartupProgress>();
        services.AddHostedService<RuntimeDatabaseRoleGuard>();

        // Provider-independent data session (transaction/RLS/SaveChanges mechanics)
        services.AddScoped<IRequestDataSession, EfRequestDataSession>();

        // Map bounded-context interfaces to ApplicationDbContext
        // Platform
        services.AddScoped<IAccountDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());
        services.AddScoped<IIdentityDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());
        services.AddScoped<IWorkspaceDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());
        services.AddScoped<IGovernanceDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());
        // Product
        services.AddScoped<IWorkManagementDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());
        services.AddScoped<IDocumentDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());
        services.AddScoped<ICollaborationDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());
        services.AddScoped<IChatDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());
        services.AddScoped<Notrelix.Application.Features.Chat.Abstractions.ISpaceSequenceAllocator, Notrelix.Infrastructure.Data.Chat.ChatSpaceSequenceAllocator>();
        services.AddScoped<Notrelix.Application.Features.Chat.Abstractions.IDirectConversationLock, Notrelix.Infrastructure.Data.Chat.ChatDirectConversationLock>();
        services.AddScoped<Notrelix.Application.Features.Chat.Abstractions.IChatReadStateStore, Notrelix.Infrastructure.Data.Chat.ChatReadStateStore>();
        services.AddScoped<Notrelix.Application.Features.Chat.Abstractions.IChatThreadReadStore, Notrelix.Infrastructure.Data.Chat.ChatThreadReadStore>();
        services.AddOptions<Notrelix.Infrastructure.Chat.ChatCallMediaOptions>()
            .Bind(configuration.GetSection(Notrelix.Infrastructure.Chat.ChatCallMediaOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<Notrelix.Infrastructure.Chat.ChatCallMediaOptions>, Notrelix.Infrastructure.Chat.ChatCallMediaOptionsValidator>();
        services.AddHttpClient(Notrelix.Infrastructure.Chat.LiveKitChatCallMediaGateway.HttpClientName);
        services.AddOptions<Notrelix.Infrastructure.Captcha.CaptchaOptions>()
            .Bind(configuration.GetSection(Notrelix.Infrastructure.Captcha.CaptchaOptions.SectionName));
        services.AddHttpClient<Notrelix.Application.Features.WorkManagement.Forms.Services.ICaptchaVerifier,
            Notrelix.Infrastructure.Captcha.TurnstileCaptchaVerifier>(client => client.Timeout = TimeSpan.FromSeconds(5));
        services.AddSingleton<Notrelix.Infrastructure.Chat.InMemoryChatCallMediaGateway>();
        services.AddSingleton<Notrelix.Infrastructure.Chat.LiveKitChatCallMediaGateway>();
        // Chat:Calls:Media:Provider picks the adapter (InMemory is the default for tests and the mock stack).
        services.AddSingleton<Notrelix.Application.Features.Chat.Calls.IChatCallMediaGateway>(sp =>
            sp.GetRequiredService<IOptions<Notrelix.Infrastructure.Chat.ChatCallMediaOptions>>().Value.Provider == Notrelix.Infrastructure.Chat.ChatCallMediaProvider.LiveKit
                ? sp.GetRequiredService<Notrelix.Infrastructure.Chat.LiveKitChatCallMediaGateway>()
                : sp.GetRequiredService<Notrelix.Infrastructure.Chat.InMemoryChatCallMediaGateway>());
        services.AddScoped<Notrelix.Infrastructure.BackgroundJobs.ChatCallMediaWebhookRunner>();
        services.AddSingleton<Notrelix.Application.Features.Chat.Calls.Commands.HandleCallMediaWebhook.IChatCallMediaWebhookProcessor, Notrelix.Infrastructure.BackgroundJobs.ChatCallMediaWebhookProcessor>();
        services.AddScoped<IAutomationDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());
        services.AddScoped<IIntegrationDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());

        // Integrations-owned physical secret persistence (M8): the opaque
        // reference authority stays with IntegrationSecretVersion; this store
        // owns the encrypted blob rows.
        services.AddScoped<
            global::Notrelix.Application.Features.Integrations.Public.Secrets.IIntegrationSecretStore,
            global::Notrelix.Infrastructure.Security.Secrets.DataProtectionIntegrationSecretStore>();
        services.AddScoped<IBillingDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());
        services.AddScoped<IReportingDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());
        // Projection
        services.AddScoped<ISearchProjectionDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());
        services.AddScoped<INotificationDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());
        services.AddScoped<IActivityProjectionDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());
        // Infrastructure
        services.AddScoped<IMessagingDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());
        services.AddScoped<IAuditDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());
        services.AddSingleton<ISecurityAuditSink, SecurityAuditSink>();
        services.AddScoped<IOpsDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());

        services.AddScoped<IWorkspaceAccessChecker, WorkspaceAccessChecker>();
        services.AddScoped<IWorkspaceAccessResolver, WorkspaceAccessResolver>();
        services.AddScoped<IAccountAccessEvaluator, AccountAccessEvaluator>();
        services.AddScoped<ITenantBootstrapStore, TenantBootstrapStore>();
        services.AddScoped<AccessGrantProjectionService>();
        services.AddScoped<IAccountGrantProjectionService, AccountGrantProjectionServiceAdapter>();
        services.AddScoped<global::Notrelix.Application.Features.Documents.Public.PageAuthorization.IPageAuthorizationFacts,
            global::Notrelix.Infrastructure.Data.Authz.PostgresPageAuthorizationFacts>();
        services.AddScoped<global::Notrelix.Application.Features.Collaboration.Public.ResourceSummary.ICollaborationResourceSummary,
            global::Notrelix.Infrastructure.CrossContext.Collaboration.ResourceSummary.PostgresCollaborationResourceSummary>();
        services.AddScoped<global::Notrelix.Application.Features.Collaboration.Public.Attachments.IBoardItemImageAttachments,
            global::Notrelix.Infrastructure.CrossContext.Collaboration.Attachments.PostgresBoardItemImageAttachments>();
        services.AddScoped<global::Notrelix.Application.Features.Collaboration.Public.Purge.ICollaborationTargetPurge,
            global::Notrelix.Infrastructure.CrossContext.Collaboration.Purge.PostgresCollaborationTargetPurge>();
        services.AddScoped<global::Notrelix.Application.Features.Collaboration.Public.Watchers.IResourceFollowers,
            global::Notrelix.Infrastructure.CrossContext.Collaboration.Watchers.PostgresResourceFollowers>();
        services.AddScoped<global::Notrelix.Application.Features.Collaboration.Public.Notifications.INotificationInbox,
            global::Notrelix.Infrastructure.CrossContext.Collaboration.Notifications.PostgresNotificationInbox>();
        services.AddScoped<global::Notrelix.Application.Features.Collaboration.Public.Notifications.IBillingNotificationIntents,
            global::Notrelix.Infrastructure.CrossContext.Collaboration.Notifications.PostgresBillingNotificationIntents>();
        services.AddScoped<global::Notrelix.Application.Features.Collaboration.Public.Notifications.IChatNotificationIntents,
            global::Notrelix.Infrastructure.CrossContext.Collaboration.Notifications.PostgresChatNotificationIntents>();
        services.AddScoped<global::Notrelix.Application.Features.Automation.Ports.IAutomationMessagePort,
            global::Notrelix.Infrastructure.CrossContext.Automation.Messaging.AutomationMessageAdapter>();
        services.AddScoped<IWorkspaceGrantProjectionService, WorkspaceGrantProjectionServiceAdapter>();
        services.AddScoped<Notrelix.Application.Features.Workspaces.Members.Services.IWorkspaceOwnerUpdateLocker,
            Notrelix.Infrastructure.Workspaces.Members.WorkspaceOwnerUpdateLocker>();
        services.AddScoped<Notrelix.Application.Features.Accounts.Public.Status.IAccountStatusFacts,
            Notrelix.Infrastructure.Accounts.Status.AccountStatusFactsReader>();
        services.AddScoped<Notrelix.Application.Features.Workspaces.Public.Sharing.IWorkspaceSharingFacts,
            Notrelix.Infrastructure.Workspaces.Sharing.WorkspaceSharingFactsReader>();
        services.AddScoped<Notrelix.Application.Features.Workspaces.Public.ApiTokens.IWorkspaceApiTokenPolicyFacts,
            Notrelix.Infrastructure.Workspaces.ApiTokens.WorkspaceApiTokenPolicyFactsReader>();
        services.AddScoped<Notrelix.Application.Features.Governance.Public.ShareLinks.IPublicShareLinkFacts,
            Notrelix.Infrastructure.CrossContext.Governance.ShareLinks.PublicShareLinkFactsReader>();
        services.AddScoped<Notrelix.Application.Features.Workspaces.Public.Members.IMemberOtherAccountFacts,
            Notrelix.Infrastructure.Workspaces.Members.MemberOtherAccountFacts>();
        services.AddScoped<Notrelix.Application.Features.Workspaces.Navigation.Services.IWorkspaceNavigationStore,
            Notrelix.Infrastructure.Workspaces.Navigation.WorkspaceNavigationStore>();
        services.AddScoped<Notrelix.Application.Features.Workspaces.Spaces.Services.ISpaceStore,
            Notrelix.Infrastructure.Workspaces.Spaces.SpaceStore>();
        services.AddScoped<global::Notrelix.Application.Features.Workspaces.Public.SpacePlacement.ISpacePlacementTargets,
            Notrelix.Infrastructure.Workspaces.Spaces.SpacePlacementTargets>();
        services.AddScoped<global::Notrelix.Application.Features.Documents.Pages.Services.IPageSubtreeStore,
            global::Notrelix.Infrastructure.Documents.Pages.PageSubtreeStore>();
        services.AddScoped<global::Notrelix.Application.Features.Documents.Blocks.Services.IPageBlockWriteLock,
            global::Notrelix.Infrastructure.Documents.Blocks.PostgresPageBlockWriteLock>();
        services.AddScoped<global::Notrelix.Application.Features.WorkManagement.Public.SpacePlacement.IBoardSpacePlacementFacts,
            global::Notrelix.Infrastructure.CrossContext.Workspaces.WorkManagement.BoardSpacePlacementFactsAdapter>();
        services.AddScoped<global::Notrelix.Application.Features.WorkManagement.Public.BoardTitles.IBoardTitleFacts,
            global::Notrelix.Infrastructure.CrossContext.Workspaces.WorkManagement.BoardTitleFactsAdapter>();
        services.AddScoped<global::Notrelix.Application.Features.Documents.Public.SpacePlacement.IPageSpacePlacementFacts,
            global::Notrelix.Infrastructure.CrossContext.Workspaces.Documents.PageSpacePlacementFactsAdapter>();
        services.AddScoped<global::Notrelix.Application.Features.Documents.Public.PageTitles.IPageTitleFacts,
            global::Notrelix.Infrastructure.CrossContext.WorkManagement.Documents.PageTitleFactsAdapter>();
        services.AddScoped<global::Notrelix.Application.Features.Documents.Public.PageBlocks.IPageBlockFacts,
            global::Notrelix.Infrastructure.CrossContext.Collaboration.Documents.PageBlockFactsAdapter>();
        services.AddScoped<global::Notrelix.Application.Features.WorkManagement.Public.BoardWork.IBoardWorkSummaryFacts,
            global::Notrelix.Infrastructure.CrossContext.Workspaces.WorkManagement.BoardWorkSummaryFactsAdapter>();
        services.AddScoped<global::Notrelix.Application.Features.WorkManagement.Public.GettingStarted.IFirstWorkItemFacts,
            global::Notrelix.Infrastructure.CrossContext.Workspaces.WorkManagement.FirstWorkItemFactsAdapter>();
        services.AddScoped<global::Notrelix.Application.Features.WorkManagement.Public.CalendarSource.IWorkItemCalendarFacts,
            global::Notrelix.Infrastructure.CrossContext.Integrations.WorkManagement.WorkItemCalendarFactsAdapter>();
        services.AddScoped<global::Notrelix.Application.Features.WorkManagement.Public.ItemNotifications.IWorkItemNotificationFacts,
            global::Notrelix.Infrastructure.CrossContext.Collaboration.WorkManagement.WorkItemNotificationFactsAdapter>();
        services.AddScoped<global::Notrelix.Application.Features.Workspaces.Public.Members.IAccountSeatOrderFacts,
            global::Notrelix.Infrastructure.CrossContext.Billing.AccountSeatOrderFactsAdapter>();
        services.AddScoped<global::Notrelix.Application.Features.Billing.Usage.IBillingUsageStore,
            global::Notrelix.Infrastructure.Billing.BillingUsageStore>();
        services.AddScoped<global::Notrelix.Application.Features.Automation.Public.RuleSlots.IAccountRuleSlotFacts,
            global::Notrelix.Infrastructure.CrossContext.Billing.AccountRuleSlotFactsAdapter>();
        services.AddScoped<global::Notrelix.Application.Features.Integrations.Public.ConnectionNames.IWorkspaceConnectionNames,
            global::Notrelix.Application.Features.Integrations.Connections.WorkspaceConnectionNames>();
        services.AddScoped<global::Notrelix.Application.Features.Integrations.Public.Notices.IIntegrationConnectionNoticeFacts,
            global::Notrelix.Application.Features.Integrations.Connections.IntegrationConnectionNoticeFacts>();
        services.AddScoped<global::Notrelix.Application.Features.WorkManagement.Public.FormNotifications.IFormNotificationFacts,
            global::Notrelix.Infrastructure.CrossContext.Collaboration.WorkManagement.FormNotificationFactsAdapter>();
        services.AddScoped<global::Notrelix.Application.Features.WorkManagement.Public.ItemActivity.IWorkItemActivityFacts,
            global::Notrelix.Infrastructure.CrossContext.Collaboration.WorkManagement.WorkItemActivityFactsAdapter>();
        services.AddScoped<global::Notrelix.Application.Features.Automation.Public.ActivityAttribution.IAutomationActivityFacts,
            global::Notrelix.Infrastructure.CrossContext.Collaboration.Automation.AutomationActivityFactsAdapter>();
        services.AddScoped<global::Notrelix.Application.Features.Automation.Public.ConnectionUsage.IAutomationConnectionUsage,
            global::Notrelix.Infrastructure.CrossContext.Integrations.Automation.AutomationConnectionUsageAdapter>();
        services.AddScoped<global::Notrelix.Application.Features.Collaboration.Activity.Ports.IResourceActivityReader,
            global::Notrelix.Infrastructure.Data.Collaboration.ResourceActivityReader>();
        services.AddScoped<global::Notrelix.Application.Features.Collaboration.Public.WorkspaceActivity.IWorkspaceActivityFeed,
            global::Notrelix.Infrastructure.Data.Collaboration.WorkspaceActivityFeed>();
        services.AddScoped<global::Notrelix.Application.Features.Collaboration.Comments.Ports.ICommentTombstoneReader,
            global::Notrelix.Infrastructure.Data.Collaboration.CommentTombstoneReader>();
        services.AddScoped<global::Notrelix.Application.Features.Documents.Public.SpaceOverview.IPageSpaceOverviewFacts,
            global::Notrelix.Infrastructure.CrossContext.Workspaces.Documents.PageSpaceOverviewFactsAdapter>();
        services.AddScoped<global::Notrelix.Application.Features.WorkManagement.Public.CommandSearch.IWorkSearchFacts,
            global::Notrelix.Infrastructure.CrossContext.Workspaces.WorkManagement.WorkSearchFactsAdapter>();
        services.AddScoped<global::Notrelix.Application.Features.Documents.Public.PageSearch.IPageSearchFacts,
            global::Notrelix.Infrastructure.CrossContext.Workspaces.Documents.PageSearchFactsAdapter>();
        services.AddScoped<global::Notrelix.Application.Features.Collaboration.Public.CommentSearch.ICommentSearchFacts,
            global::Notrelix.Infrastructure.CrossContext.Workspaces.Collaboration.CommentSearchFactsAdapter>();
        services.AddScoped<global::Notrelix.Application.Features.Collaboration.Public.CommentActivity.ICommentActivityFacts,
            global::Notrelix.Infrastructure.CrossContext.Analytics.Collaboration.CommentActivityFactsAdapter>();
        services.AddScoped<Notrelix.Application.Features.WorkManagement.Ordering.IWorkOrderingScopeLock,
            Notrelix.Infrastructure.Data.WorkManagement.PostgresWorkOrderingScopeLock>();
        services.AddScoped<Notrelix.Application.Features.Collaboration.Abstractions.IAttachmentTargetLock,
            Notrelix.Infrastructure.Data.Collaboration.PostgresAttachmentTargetLock>();
        services.AddScoped<Notrelix.Application.Features.Collaboration.Abstractions.IReactionWriteLock,
            Notrelix.Infrastructure.Data.Collaboration.PostgresReactionWriteLock>();
        services.AddScoped<Notrelix.Application.Features.Collaboration.Abstractions.IWatcherWriteLock,
            Notrelix.Infrastructure.Data.Collaboration.PostgresWatcherWriteLock>();
        services.AddScoped<Notrelix.Application.Features.WorkManagement.Transfer.IBoardTransferJobs, Notrelix.Infrastructure.Data.Ops.BoardTransferJobs>();
        services.AddScoped<Notrelix.Application.Features.Analytics.Abstractions.IDashboardExportJobs, Notrelix.Infrastructure.Data.Ops.DashboardExportJobs>();
        services.AddSingleton<Notrelix.Application.Features.WorkManagement.Transfer.ITransferProgress, Notrelix.Infrastructure.Data.Ops.TransferProgress>();
        services.AddScoped<Notrelix.Application.Features.WorkManagement.BoardItems.Services.IBoardItemKeyAllocator,
            Notrelix.Infrastructure.Data.WorkManagement.PostgresBoardItemKeyAllocator>();
        services.AddScoped<Notrelix.Application.Features.WorkManagement.BoardItems.Services.IBoardItemKeyAliases,
            Notrelix.Infrastructure.Data.WorkManagement.PostgresBoardItemKeyAliases>();
        services.AddScoped<Notrelix.Application.Features.WorkManagement.BoardItems.Services.IBoardItemReminders,
            Notrelix.Infrastructure.Data.WorkManagement.PostgresBoardItemReminders>();
        services.AddScoped<Notrelix.Application.Features.WorkManagement.BoardItems.Services.IBoardItemViews,
            Notrelix.Infrastructure.Data.WorkManagement.PostgresBoardItemViews>();
        services.AddScoped<Notrelix.Application.Features.WorkManagement.BoardItems.Services.IBoardItemPageReader,
            Notrelix.Infrastructure.Data.WorkManagement.PostgresBoardItemPageReader>();
        services.AddSingleton<Notrelix.Application.Common.Data.IOrderingConflictClassifier,
            Notrelix.Infrastructure.Data.WorkManagement.PostgresOrderingConflictClassifier>();
        services.AddScoped<IResourceLocator, ResourceLocator>();
        services.AddScoped<IAccessFactsProvider, Notrelix.Infrastructure.Data.Authz.PostgresAccessFactsProvider>();
        services.AddScoped<global::Notrelix.Application.Features.Governance.Public.Visibility.IResourceVisibility,
            Notrelix.Infrastructure.Data.Authz.PostgresResourceVisibility>();
        services.AddScoped<global::Notrelix.Application.Features.Governance.Public.Access.IGuestResourceAccessActions,
            Notrelix.Infrastructure.Data.Authz.GuestResourceAccessActionsAdapter>();
        services.AddScoped<global::Notrelix.Application.Features.Documents.Pages.Services.IPageBacklinkReader,
            global::Notrelix.Infrastructure.Documents.Pages.PageBacklinkReader>();
        services.AddScoped<global::Notrelix.Application.Features.Governance.Public.Access.IResourceCreatorGrant,
            Notrelix.Infrastructure.Data.Authz.ResourceCreatorGrantAdapter>();
        services.AddScoped<global::Notrelix.Application.Features.Governance.Public.Access.IGuestResourceInvitationFacts,
            Notrelix.Infrastructure.Data.Authz.GuestResourceInvitationFactsAdapter>();
        services.AddScoped<global::Notrelix.Application.Features.Governance.Abstractions.IResourceAccessEntriesReader,
            Notrelix.Infrastructure.Data.Authz.PostgresResourceAccessEntriesReader>();
        services.AddScoped<global::Notrelix.Application.Features.WorkManagement.Public.BoardAccess.IBoardAccessSubjectFacts,
            global::Notrelix.Infrastructure.CrossContext.Governance.WorkManagement.BoardAccessSubjectFactsAdapter>();
        services.AddScoped<global::Notrelix.Application.Features.WorkManagement.Public.Authorization.IBoardChildAuthorizationFacts,
            global::Notrelix.Infrastructure.CrossContext.Governance.WorkManagement.BoardChildAuthorizationFactsAdapter>();
        services.AddScoped<global::Notrelix.Application.Features.WorkManagement.Ports.Realtime.IBoardRealtimeScopeFacts,
            global::Notrelix.Infrastructure.CrossContext.WorkManagement.Realtime.BoardRealtimeScopeAdapter>();
        services.AddScoped<IActorLookupService, ActorLookupService>();
        services.AddScoped<IMemberPhoneLookup, MemberPhoneLookup>();
        services.AddScoped<global::Notrelix.Application.Features.Workspaces.Abstractions.IWorkspaceSlugResolver, Notrelix.Infrastructure.Workspaces.Workspaces.WorkspaceSlugResolver>();
        services.AddScoped<global::Notrelix.Application.Features.Identity.OAuth.Abstractions.IOAuthIdentityProbe, Notrelix.Infrastructure.Identity.OAuth.OAuthIdentityProbe>();
        services.AddScoped<global::Notrelix.Application.Features.Identity.Registration.Ports.IEmailRegistrationProbe, Notrelix.Infrastructure.Identity.Registration.EmailRegistrationProbe>();
        services.AddScoped<global::Notrelix.Application.Features.Identity.Users.Ports.IMemberEmailReadPort, Notrelix.Infrastructure.Identity.Users.MemberEmailReader>();
        services.AddScoped<global::Notrelix.Application.Features.Identity.Public.DeliveryAddresses.IMemberDeliveryAddresses, Notrelix.Infrastructure.Identity.Users.MemberDeliveryAddresses>();
        services.AddScoped<global::Notrelix.Application.Features.Identity.Profiles.Ports.IAvatarStorageKeyReadPort, Notrelix.Infrastructure.Identity.Profiles.AvatarStorageKeyLookup>();
        services.AddScoped<Notrelix.Application.Features.Governance.Abstractions.IResourceAccessChangeReader, Notrelix.Infrastructure.Data.Authz.EfResourceAccessChangeReader>();
        services.AddScoped<Notrelix.Application.Features.Governance.Abstractions.IAuditLogReader, Notrelix.Infrastructure.Auditing.EfAuditLogReader>();
        services.AddScoped(sp => ActivatorUtilities.CreateInstance<ApplicationDbContextInitialiser>(
            sp, sp.GetRequiredService<OwnerDbContextProvider>().Context));
        services.AddScoped(sp => new RlsPolicyApplier(
            sp.GetRequiredService<OwnerDbContextProvider>().Context,
            sp.GetRequiredService<ILogger<RlsPolicyApplier>>()));
        services.AddScoped(sp => new RlsLoginRoleProvisioningService(
            sp.GetRequiredService<OwnerDbContextProvider>().Context,
            configuration,
            sp.GetRequiredService<ILogger<RlsLoginRoleProvisioningService>>()));
        services.AddScoped<RlsSessionContext>();
        services.AddScoped<IRlsSessionContext>(sp => sp.GetRequiredService<RlsSessionContext>());

        services.AddScoped<IDateTimeProvider, DateTimeProvider>();

        // Cross-context runtime bindings live in CrossContextRegistration
        // (AddCrossContextBindings) — see CrossContextRegistration.cs.

        // Analytics-owned placement projection maintenance
        services.AddScoped<
            Notrelix.Application.Features.Analytics.Placements.Services.WorkspaceWorkItemPlacementService>();
        services.AddScoped<Notrelix.Application.Features.Analytics.Abstractions.IPlacementProjectionLock, Notrelix.Infrastructure.Data.Analytics.PostgresPlacementProjectionLock>();
        services.AddScoped<Notrelix.Application.Features.Analytics.Abstractions.IUsageRollupReader, Notrelix.Infrastructure.Data.Analytics.UsageRollupReader>();
        services.AddScoped<Notrelix.Application.Features.Analytics.Abstractions.IUsageRollupWriter, Notrelix.Infrastructure.Data.Analytics.UsageRollupWriter>();

        // Outbox persistence infrastructure.
        services.AddSingleton<IEventTypeRegistry, Notrelix.Infrastructure.Messaging.EventTypeRegistry>();
        services.AddSingleton<IOutboxWakeSignal, Notrelix.Infrastructure.Messaging.OutboxWakeSignal>();
        services.AddSingleton<IClassificationPolicy>(_ =>
            ClassificationPolicy.CreateBuilder()
                .Build());
        services.AddSingleton<IDeliveryPolicy>(_ =>
            DeliveryPolicy.CreateBuilder()
                .Build());

        return services;
    }
}

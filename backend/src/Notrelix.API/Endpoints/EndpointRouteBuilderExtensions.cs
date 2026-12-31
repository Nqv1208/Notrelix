using Notrelix.API.Endpoints.Chat.Blocks;
using Notrelix.API.Endpoints.Chat.ChannelGroups;
using Notrelix.API.Endpoints.Chat.Channels;
using Notrelix.API.Endpoints.Chat.Conversations;
using Notrelix.API.Endpoints.Chat.Links;
using Notrelix.API.Endpoints.Chat.Members;
using Notrelix.API.Endpoints.Chat.Threads;
using Notrelix.API.Endpoints.Chat.Messages;
using Notrelix.API.Endpoints.Chat.Permissions;
using Notrelix.API.Endpoints.Chat.Retention;
using Notrelix.API.Endpoints.Chat.Exports;
using Notrelix.API.Endpoints.Chat.Pins;
using Notrelix.API.Endpoints.Chat.Search;
using Notrelix.API.Endpoints.Chat.Attachments;
using Notrelix.API.Endpoints.Chat.Mentions;
using Notrelix.API.Endpoints.Chat.Calls;
using Notrelix.API.Endpoints.Chat.Reactions;
using Notrelix.API.Endpoints.Chat.ReadState;
using Notrelix.API.Endpoints.Admin;
using Notrelix.API.Endpoints.WorkManagement.Limits;
using Notrelix.API.Endpoints.Identity.Users;
using Notrelix.API.Realtime;
using Notrelix.Infrastructure.Options;
using Notrelix.API.Endpoints.Automation.Executions;
using Notrelix.API.Endpoints.Automation.Rules;
using Notrelix.API.Endpoints.Analytics;
using Notrelix.API.Endpoints.Billing;
using Notrelix.API.Endpoints.Billing.Webhooks;
using Notrelix.API.Endpoints.Collaboration.Activity;
using Notrelix.API.Endpoints.Collaboration.Attachments;
using Notrelix.API.Endpoints.Collaboration.Comments;
using Notrelix.API.Endpoints.Collaboration.Mentions;
using Notrelix.API.Endpoints.Collaboration.Watchers;
using Notrelix.API.Endpoints.Collaboration.ReadStates;
using Notrelix.API.Endpoints.Collaboration.Notifications;
using Notrelix.API.Endpoints.Collaboration.Preferences;
using Notrelix.API.Endpoints.Accounts;
using Notrelix.API.Endpoints.Documents.Blocks;
using Notrelix.API.Endpoints.Documents.Pages;
using Notrelix.API.Endpoints.Documents.Templates;
using Notrelix.API.Endpoints.Documents.Versions;
using Notrelix.API.Endpoints.Integrations.Calendar;
using Notrelix.API.Endpoints.Integrations.Connections;
using Notrelix.API.Endpoints.Governance.AuditLog;
using Notrelix.API.Endpoints.Governance.ResourcePermissions;
using Notrelix.API.Endpoints.Governance.ShareLinks;
using Notrelix.API.Endpoints.Governance.Roles;
using Notrelix.API.Endpoints.Health;
using Notrelix.API.Endpoints.Documents.Collab;
using Notrelix.API.Endpoints.Operator;
using Notrelix.API.Endpoints.Identity.ApiTokens;
using Notrelix.API.Endpoints.Identity.Auth;
using Notrelix.API.Endpoints.Identity.Profile;
using Notrelix.API.Endpoints.WorkManagement.BoardFields;
using Notrelix.API.Endpoints.WorkManagement.BoardGroups;
using Notrelix.API.Endpoints.WorkManagement.BoardItems;
using Notrelix.API.Endpoints.WorkManagement.Boards;
using Notrelix.API.Endpoints.WorkManagement.BoardViews;
using Notrelix.API.Endpoints.WorkManagement.Checklists;
using Notrelix.API.Endpoints.WorkManagement.Approvals;
using Notrelix.API.Endpoints.WorkManagement.Forms;
using Notrelix.API.Endpoints.WorkManagement.Labels;
using Notrelix.API.Endpoints.WorkManagement.BoardPreferences;
using Notrelix.API.Endpoints.WorkManagement.SavedFilters;
using Notrelix.API.Endpoints.WorkManagement.Relations;
using Notrelix.API.Endpoints.WorkManagement.Templates;
using Notrelix.API.Endpoints.Workspaces.Activity;
using Notrelix.API.Endpoints.Workspaces.Invitations;
using Notrelix.API.Endpoints.Workspaces.Members;
using Notrelix.API.Endpoints.Workspaces.Navigation;
using Notrelix.API.Endpoints.Workspaces.Onboarding;
using Notrelix.API.Endpoints.Workspaces.Search;
using Notrelix.API.Endpoints.Workspaces.Settings;
using Notrelix.API.Endpoints.Workspaces.Spaces;
using Notrelix.API.Endpoints.Workspaces.Teams;
using Notrelix.API.Endpoints.Workspaces.Workspaces;

namespace Notrelix.API.Endpoints;

public static class EndpointRouteBuilderExtensions
{
    /// <summary>
    /// Maps the endpoints of the roles this process runs. Health endpoints are mapped in every role;
    /// the realtime gateway only with <c>realtime</c>; every REST endpoint only with <c>api</c>.
    /// </summary>
    public static IEndpointRouteBuilder MapEndpoints(this IEndpointRouteBuilder app)
    {
        var roles = app.ServiceProvider.GetService<RuntimeRoles>() ?? RuntimeRoles.All;

        app.MapHealthEndpoints();

        if (roles.RunsRealtime)
        {
            app.MapRealtimeGateway();
        }

        if (roles.RunsApi)
        {
            app.MapApiEndpoints();
        }

        return app;
    }

    private static IEndpointRouteBuilder MapApiEndpoints(this IEndpointRouteBuilder app)
    {
        // Auth & Identity
        app.RegisterAuthEndpoints();
        app.RegisterProfileEndpoints();
        app.RegisterUserAvatarEndpoints();
        app.RegisterApiTokenEndpoints();

        // Accounts
        app.RegisterAccountEndpoints();

        // Workspace
        app.RegisterWorkspaceEndpoints();
        app.RegisterSettingsEndpoints();
        app.RegisterMemberEndpoints();
        app.RegisterInvitationEndpoints();
        app.RegisterSpaceEndpoints();
        app.RegisterTeamEndpoints();
        app.RegisterWorkspaceActivityEndpoints();
        app.RegisterWorkspaceNavigationEndpoints();
        app.RegisterWorkspaceSearchEndpoints();
        app.RegisterWorkspaceOnboardingEndpoints();

        // Document
        app.AddPageEndpoints();
        app.AddBlockEndpoints();
        app.AddCollabEndpoints();
        app.AddVersionEndpoints();
        app.AddTemplateEndpoints();

        // Integrations - Calendar
        app.AddCalendarEndpoints();
        app.AddIntegrationConnectionEndpoints();
        app.AddRepositoryEndpoints();

        // WorkManagement - Boards
        app.RegisterWorkManagementBoardEndpoints();

        // WorkManagement - BoardFields
        app.RegisterBoardFieldEndpoints();

        // WorkManagement - BoardViews
        app.RegisterBoardViewEndpoints();

        // WorkManagement - BoardItems
        app.RegisterBoardItemEndpoints();

        // WorkManagement - BoardGroups
        app.MapBoardGroups();

        // WorkManagement - Checklists
        app.RegisterChecklistEndpoints();

        // WorkManagement - Labels
        app.MapLabels();

        // WorkManagement - SavedFilters
        app.MapSavedFilters();

        // WorkManagement - BoardPreferences
        app.MapBoardPreferences();

        // WorkManagement - Forms
        app.MapForms();

        // WorkManagement - Approvals
        app.MapApprovals();

        // WorkManagement - Relations
        app.MapRelations();

        // WorkManagement - Templates
        app.MapTemplates();

        // WorkManagement - Limits (D78.8)
        app.MapWorkLimits();

        // Collaboration
        app.RegisterBoardItemActivityEndpoints();
        app.MapAttachmentsEndpoints();
        app.MapPageAttachmentsEndpoints();
        app.MapCommentsEndpoints();
        app.MapMentionSuggestionsEndpoints();
        app.MapChannelRoutes();
        app.MapChannelMemberRoutes();
        app.MapChannelGroupRoutes();
        app.MapMessageRoutes();
        app.MapThreadRoutes();
        app.MapPinRoutes();
        app.MapReactionRoutes();
        app.MapCallRoutes();
        app.MapCallMediaWebhookRoute();
        app.MapChatAttachmentRoutes();
        app.MapChannelPermissionRoutes();
        app.MapChatRetentionRoutes();
        app.MapChatExportRoutes();
        app.MapChatSearchRoutes();
        app.MapChatLinkRoutes();
        app.MapMentionRoutes();
        app.MapConversationRoutes();
        app.MapBlockRoutes();
        app.MapReadStateRoutes();
        app.MapWatchersEndpoints();
        app.MapPageWatchersEndpoints();
        app.MapCommentReadStatesEndpoints();
        app.RegisterNotificationPreferenceEndpoints();
        app.RegisterInboxEndpoints();

        // Governance
        app.MapResourcePermissionsEndpoints();
        app.MapShareLinksEndpoints();
        app.MapCustomRoleEndpoints_();
        app.MapAuditLogEndpoints_();

        // Automation
        app.MapRulesEndpoints();
        app.MapExecutionsEndpoints();

        // Billing
        app.MapBillingEndpoints();
        app.MapStripeWebhookRoute();
        app.MapAnalyticsEndpoints();

        // Admin
        app.MapOutboxDiagnosticsEndpoints();

        // Platform operator console (own scheme, own database login)
        app.MapOperatorEndpoints();
        Notrelix.API.Endpoints.Accounts.MapScimEndpoints.MapScim(app);

        return app;
    }
}

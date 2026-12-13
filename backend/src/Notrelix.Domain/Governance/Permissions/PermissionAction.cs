namespace Notrelix.Domain.Governance.Permissions;

public enum PermissionAction
{
    CreateWorkspace,
    ViewWorkspace,
    ManageWorkspace,
    ArchiveWorkspace,
    RestoreWorkspace,
    ViewMembers,
    InviteMember,
    ChangeMemberRole,
    RemoveMember,
    ManageWorkspaceSettings,
    ManageSpaces,
    ManageTeams,
    DeleteWorkspace,
    ViewBoard,
    CreateBoard,
    ManageBoardPermission,
    CreateBoardView,
    UpdateBoardView,
    ShareBoardView,
    CreateField,
    UpdateField,
    DeleteField,
    CreateItem,
    UpdateItem,
    MoveItem,
    AssignItem,
    SharePage,
    ManageBoard,
    ViewPage,
    UpdatePage,
    DeletePage,
    ManageAccount,
    CreatePage,
    ArchivePage,
    ManagePagePermission,
    CreateComment,
    ManageIntegrations,
    ManageMemberProfile,
    ManageApiTokens,
    ManageAutomation,
    ReadAudit,
    ViewBilling,
    // Billing writes that spend money or change the subscription: checkout, portal, trial, sales contact, plan changes. The name, not the position, is the persisted identity.
    ManageBilling,

    // Chat (docs/workstreams/teams/chat.md section 9). Appended: the names are the persisted action identity.
    ChatChannelCreate,
    ChatChannelManage,
    ChatGroupManage,
    ChatMemberInvite,
    ChatMessagePost,
    ChatMessageModerate,
    ChatMentionBroadcast,
    ChatMessagePin,
    ChatMessageReact,
    ChatSearch,
    ChatCallStart,

    // Account security policy (the Account MFA requirement): Owner only, never carried by a role.
    ManageAccountSecurity,

    // Analytics: making a dashboard visible to the whole workspace. Appended: the names are the persisted action identity.
    ManageDashboards,

    // Account lifecycle (close and reopen): Owner only, never carried by a role.
    ManageAccountLifecycle,
}

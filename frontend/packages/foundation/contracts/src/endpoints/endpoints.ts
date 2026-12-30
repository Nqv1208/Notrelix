export const endpoints = {
  auth: {
    login: "/auth/login",
    register: "/auth/register",
    refresh: "/auth/refresh",
    csrf: "/auth/csrf",
    logout: "/auth/logout",
    forgotPassword: "/auth/forgot-password",
    resetPassword: "/auth/reset-password",
    profile: "/auth/me",
    bootstrap: "/auth/bootstrap",
    changePassword: "/auth/change-password",
    setPassword: "/auth/set-password",
    // Identity.Security.* / Identity.Sessions.* / Identity.Mfa.*
    securitySummary: "/auth/security/summary",
    securityActivity: "/auth/security/activity",
    stepUpRequirement: "/auth/security/step-up/requirement",
    stepUpCompleteMfa: "/auth/security/step-up/complete-mfa",
    stepUpCompletePassword: "/auth/security/step-up/complete-password",
    // The provider re-authentication: `oauthStepUpStart` (a POST) answers the provider's URL, the browser
    // leaves for it, the backend hands the proof back in an httpOnly cookie, and `stepUpClaimProvider` reads it once.
    stepUpClaimProvider: "/auth/security/step-up/claim-provider",
    oauthStepUpStart: (provider: string) =>
      `/auth/oauth/${encodeURIComponent(provider)}/step-up/start`,
    // Linking leaves for the provider (a browser navigation that carries a spent step-up proof);
    // unlinking is a plain write.
    oauthLinkStart: (provider: string) =>
      `/auth/oauth/${encodeURIComponent(provider)}/link/start`,
    oauthUnlink: (provider: string) =>
      `/auth/oauth/${encodeURIComponent(provider)}/unlink`,
    sessions: "/auth/sessions",
    sessionRevoke: (sessionId: string) =>
      `/auth/sessions/${encodeURIComponent(sessionId)}/revoke`,
    sessionsRevokeOthers: "/auth/sessions/revoke-others",
    mfaEnrollmentStart: "/auth/mfa/enrollment/start",
    mfaEnrollmentVerify: "/auth/mfa/enrollment/verify",
    mfaDisable: "/auth/mfa/disable",
    mfaRecoveryCodes: "/auth/mfa/recovery-codes/regenerate",
  },
  users: {
    updateProfile: "/profile",
    // Identity.Profile.UpdateEmail: asks for a new sign-in email; the answer is the same for every address.
    email: "/profile/email",
    // Identity.Profile.GetPreferences / UpdatePreferences.
    preferences: "/profile/preferences",
    // Identity.Profile.UploadAvatar (PUT, multipart part `file`) / RemoveAvatar (DELETE).
    avatar: "/profile/avatar",
  },
  account: {
    // Workspaces.Members.ListMyWorkspaces / SetDefaultWorkspace / LeaveWorkspace.
    workspaces: "/account/workspaces",
    defaultWorkspace: "/account/default-workspace",
    leaveWorkspace: (workspaceId: string) =>
      `/account/workspaces/${encodeURIComponent(workspaceId)}`,
  },
  workspaces: {
    list: "/workspaces",
    // Identity.ApiTokens.List / Create (the issue) and Revoke.
    apiTokens: (workspaceId: string) => `/workspaces/${workspaceId}/api-tokens`,
    apiToken: (workspaceId: string, tokenId: string) =>
      `/workspaces/${workspaceId}/api-tokens/${tokenId}`,
    detail: (workspaceId: string) => `/workspaces/${workspaceId}`,
    // Governance.Roles.ListForWorkspace: built-in and custom roles, who holds each custom one, whether the plan gives them.
    roles: (workspaceId: string) => `/workspaces/${workspaceId}/roles`,
    // Governance.Roles.Assign (PUT) and Governance.Roles.Remove (DELETE).
    memberCustomRole: (workspaceId: string, userId: string) =>
      `/workspaces/${workspaceId}/members/${userId}/custom-role`,
    // Governance.Access.Explain: why one person can or cannot do one action (each read is audited).
    accessExplanations: (workspaceId: string) =>
      `/workspaces/${workspaceId}/access-explanations`,
    // Governance.AuditLog.List (Owner and Admin) and Governance.AuditLog.Export (Owner only, CSV).
    auditLogs: (workspaceId: string) => `/workspaces/${workspaceId}/audit-logs`,
    auditLogExport: (workspaceId: string) =>
      `/workspaces/${workspaceId}/audit-logs/export`,
    // Workspaces.Workspaces.GetWorkspaceDashboard: the figures for Owner and Admin.
    dashboard: (workspaceId: string) => `/workspaces/${workspaceId}/dashboard`,
    invitationByToken: (token: string) =>
      `/workspaces/invitations/by-token/${token}`,
    // The signed-in person's own invitations (Workspaces.Invitations.GetUserPendingInvitations,
    // AcceptInvitationById, DeclineInvitation).
    pendingInvitations: "/invitations/pending",
    acceptInvitationById: (invitationId: string) =>
      `/invitations/${encodeURIComponent(invitationId)}/accept`,
    declineInvitation: (invitationId: string) =>
      `/invitations/${encodeURIComponent(invitationId)}/decline`,
    // Per-member navigation state (WX-BE-001/002): references only.
    recents: (workspaceId: string) => `/workspaces/${workspaceId}/recents`,
    pins: (workspaceId: string) => `/workspaces/${workspaceId}/pins`,
    pin: (workspaceId: string, kind: string, resourceId: string) =>
      `/workspaces/${workspaceId}/pins/${encodeURIComponent(kind)}/${resourceId}`,
    // Workspace profile, settings and lifecycle (producer: Workspaces.Workspaces.*).
    profile: (workspaceId: string) => `/workspaces/${workspaceId}/profile`,
    // Workspaces.Workspaces.ChangeWorkspaceSlug (Owner only, expectedVersion in the body).
    slug: (workspaceId: string) => `/workspaces/${workspaceId}/slug`,
    // The signed-in member's own job title (Workspaces.Members.UpdateMyJobTitle).
    myJobTitle: (workspaceId: string) =>
      `/workspaces/${workspaceId}/members/me/job-title`,
    // Billing.Plan.Get: the plan the workspace's account is on (Account administration overview, Owner).
    billingPlan: (workspaceId: string) =>
      `/workspaces/${workspaceId}/billing/plan`,
    myMembership: (workspaceId: string) =>
      `/workspaces/${workspaceId}/members/me`,
    settings: (workspaceId: string) => `/workspaces/${workspaceId}/settings`,
    // Workspaces.Settings.UpdateApiTokenPolicy (Owner only): the longest lifetime of a new API token.
    apiTokenPolicy: (workspaceId: string) =>
      `/workspaces/${workspaceId}/settings/api-token-policy`,
    archive: (workspaceId: string) => `/workspaces/${workspaceId}/archive`,
    unarchive: (workspaceId: string) =>
      `/workspaces/${workspaceId}/archive/unarchive`,
    // Workspaces.Workspaces.DeleteWorkspace (Owner only, expectedVersion in the query) / RestoreWorkspace
    // (Owner only, inside the 30-day window).
    remove: (workspaceId: string, expectedVersion: number) =>
      `/workspaces/${workspaceId}?expectedVersion=${expectedVersion}`,
    restore: (workspaceId: string) => `/workspaces/${workspaceId}/restore`,
    // Workspaces.Workspaces.TransferOwnership (an active Owner only, to an active non-Guest member).
    transferOwnership: (workspaceId: string) =>
      `/workspaces/${workspaceId}/transfer-ownership`,
    activity: (workspaceId: string) => `/workspaces/${workspaceId}/activity`,
    // Members (Workspaces.Members.*). Inviting is POST on the members route.
    members: (workspaceId: string) => `/workspaces/${workspaceId}/members`,
    // Workspaces.Members.InviteMembers: one to 50 addresses, one outcome each.
    inviteMembers: (workspaceId: string) =>
      `/workspaces/${workspaceId}/members/bulk`,
    member: (workspaceId: string, userId: string) =>
      `/workspaces/${workspaceId}/members/${userId}`,
    suspendMember: (workspaceId: string, userId: string) =>
      `/workspaces/${workspaceId}/members/${userId}/suspend`,
    activateMember: (workspaceId: string, userId: string) =>
      `/workspaces/${workspaceId}/members/${userId}/activate`,
    // Invitations (Workspaces.Invitations.*).
    invitations: (workspaceId: string) =>
      `/workspaces/${workspaceId}/invitations`,
    invitation: (workspaceId: string, invitationId: string) =>
      `/workspaces/${workspaceId}/invitations/${invitationId}`,
    invitationRole: (workspaceId: string, invitationId: string) =>
      `/workspaces/${workspaceId}/invitations/${invitationId}/role`,
    resendInvitation: (workspaceId: string, invitationId: string) =>
      `/workspaces/${workspaceId}/invitations/${invitationId}/resend`,
    // My Work read (WorkManagement.BoardItems.ListMyWork, WX-BE-005).
    myWorkItems: (workspaceId: string) =>
      `/workspaces/${workspaceId}/my-work/items`,
    // Space org tree (Workspaces.Spaces.*, WSP-021..025, OT-4).
    spaces: (workspaceId: string) => `/workspaces/${workspaceId}/spaces`,
    spaceTree: (workspaceId: string) =>
      `/workspaces/${workspaceId}/spaces/tree`,
    space: (workspaceId: string, spaceId: string) =>
      `/workspaces/${workspaceId}/spaces/${spaceId}`,
    spaceDescription: (workspaceId: string, spaceId: string) =>
      `/workspaces/${workspaceId}/spaces/${spaceId}/description`,
    spaceVisibility: (workspaceId: string, spaceId: string) =>
      `/workspaces/${workspaceId}/spaces/${spaceId}/visibility`,
    spaceType: (workspaceId: string, spaceId: string) =>
      `/workspaces/${workspaceId}/spaces/${spaceId}/type`,
    spaceArchive: (workspaceId: string, spaceId: string) =>
      `/workspaces/${workspaceId}/spaces/${spaceId}/archive`,
    spaceUnarchive: (workspaceId: string, spaceId: string) =>
      `/workspaces/${workspaceId}/spaces/${spaceId}/unarchive`,
    // Workspaces.Spaces.GetDeletedSpaces: the deleted Spaces inside the 30-day restore window.
    spacesDeleted: (workspaceId: string) =>
      `/workspaces/${workspaceId}/spaces/deleted`,
    // Workspaces.Spaces.RestoreSpace (POST, no expected version; DELETE on `space` is Workspaces.Spaces.DeleteSpace and sends `?expectedVersion=`).
    spaceRestore: (workspaceId: string, spaceId: string) =>
      `/workspaces/${workspaceId}/spaces/${spaceId}/restore`,
    spaceMove: (workspaceId: string, spaceId: string) =>
      `/workspaces/${workspaceId}/spaces/${spaceId}/move`,
    spaceMembers: (workspaceId: string, spaceId: string) =>
      `/workspaces/${workspaceId}/spaces/${spaceId}/members`,
    spaceMember: (
      workspaceId: string,
      spaceId: string,
      subjectType: string,
      subjectId: string,
    ) =>
      `/workspaces/${workspaceId}/spaces/${spaceId}/members/${subjectType}/${subjectId}`,
    // Teams (Workspaces.Teams.*), read as Space member subjects.
    teams: (workspaceId: string) => `/workspaces/${workspaceId}/teams`,
    team: (workspaceId: string, teamId: string) =>
      `/workspaces/${workspaceId}/teams/${teamId}`,
    teamDescription: (workspaceId: string, teamId: string) =>
      `/workspaces/${workspaceId}/teams/${teamId}/description`,
    teamArchive: (workspaceId: string, teamId: string) =>
      `/workspaces/${workspaceId}/teams/${teamId}/archive`,
    teamUnarchive: (workspaceId: string, teamId: string) =>
      `/workspaces/${workspaceId}/teams/${teamId}/unarchive`,
    // Workspaces.Teams.GetDeletedTeams (Owner or Admin): the Teams deleted from the Workspace, newest first.
    teamsDeleted: (workspaceId: string) =>
      `/workspaces/${workspaceId}/teams/deleted`,
    // Workspaces.Teams.RestoreTeam (POST, no expected version; DELETE on `team` takes expectedVersion in the query).
    teamRestore: (workspaceId: string, teamId: string) =>
      `/workspaces/${workspaceId}/teams/${teamId}/restore`,
    teamMembers: (workspaceId: string, teamId: string) =>
      `/workspaces/${workspaceId}/teams/${teamId}/members`,
    teamMember: (workspaceId: string, teamId: string, userId: string) =>
      `/workspaces/${workspaceId}/teams/${teamId}/members/${userId}`,
    teamMemberRole: (workspaceId: string, teamId: string, userId: string) =>
      `/workspaces/${workspaceId}/teams/${teamId}/members/${userId}/role`,
  },
  pages: {
    list: (workspaceId: string) => `/workspaces/${workspaceId}/pages`,
    tree: (workspaceId: string) => `/workspaces/${workspaceId}/pages/tree`,
    detail: (pageId: string) => `/pages/${pageId}`,
    // Collaboration.Watchers.GetPageFollowing / FollowPage / UnfollowPage.
    following: (pageId: string) => `/pages/${pageId}/following`,
    // Collaboration.ReadStates.GetPageReadState / MarkPageCommentsRead.
    readState: (pageId: string) => `/pages/${pageId}/read-state`,
    duplicate: (workspaceId: string, pageId: string) =>
      `/workspaces/${workspaceId}/pages/${pageId}/duplicate`,
    breadcrumb: (pageId: string) => `/pages/${pageId}/breadcrumb`,
    blocks: (pageId: string) => `/pages/${pageId}/blocks`,
    comments: (pageId: string) => `/pages/${pageId}/comments`,
    commentsPage: (pageId: string) => `/pages/${pageId}/comments/page`,
    mentionSuggestions: (pageId: string) =>
      `/pages/${pageId}/mention-suggestions`,
    activity: (pageId: string) => `/pages/${pageId}/activity`,
    search: (workspaceId: string) => `/workspaces/${workspaceId}/pages/search`,
    move: (pageId: string) => `/pages/${pageId}/move`,
    moveToSpace: (pageId: string) => `/pages/${pageId}/move-to-space`,
    archive: (pageId: string) => `/pages/${pageId}/archive`,
    restore: (pageId: string) => `/pages/${pageId}/restore`,
    trash: (workspaceId: string) => `/workspaces/${workspaceId}/pages/trash`,
    backlinks: (pageId: string) => `/pages/${pageId}/backlinks`,
    // WorkManagement.BoardItems.ListPageLinkedItems: the page's "Related work".
    linkedItems: (pageId: string) => `/pages/${pageId}/linked-items`,
    // Documents.Versions.*: the page's history entries.
    versions: (pageId: string) => `/pages/${pageId}/versions`,
    version: (pageId: string, versionId: string) =>
      `/pages/${pageId}/versions/${versionId}`,
    restoreVersion: (pageId: string, versionId: string) =>
      `/pages/${pageId}/versions/${versionId}/restore`,
  },
  // Documents.Templates.*: workspace page templates.
  pageTemplates: {
    list: (workspaceId: string) => `/workspaces/${workspaceId}/page-templates`,
    createPage: (workspaceId: string, templateId: string) =>
      `/workspaces/${workspaceId}/page-templates/${templateId}/pages`,
    detail: (workspaceId: string, templateId: string) =>
      `/workspaces/${workspaceId}/page-templates/${templateId}`,
    archive: (workspaceId: string, templateId: string) =>
      `/workspaces/${workspaceId}/page-templates/${templateId}/archive`,
  },
  // WorkManagement.Templates.*: workspace board templates.
  boardTemplates: {
    list: (workspaceId: string) => `/workspaces/${workspaceId}/templates`,
    saveBoard: (boardId: string) => `/boards/${boardId}/templates`,
    detail: (templateId: string) => `/templates/${templateId}`,
    publish: (templateId: string) => `/templates/${templateId}/publish`,
    archive: (templateId: string) => `/templates/${templateId}/archive`,
    createBoard: (templateId: string) =>
      `/templates/${templateId}/create-board`,
  },
  pageAttachments: {
    list: (pageId: string) => `/pages/${pageId}/attachments`,
    files: (pageId: string) => `/pages/${pageId}/attachments/files`,
    content: (pageId: string, attachmentId: string) =>
      `/pages/${pageId}/attachments/${attachmentId}/content`,
    detail: (pageId: string, attachmentId: string) =>
      `/pages/${pageId}/attachments/${attachmentId}`,
  },
  blocks: {
    detail: (pageId: string, blockId: string) =>
      `/pages/${pageId}/blocks/${blockId}`,
    reorder: "/blocks/reorder",
    batch: (pageId: string) => `/pages/${pageId}/blocks/batch`,
  },
  // WorkManagement.Labels.Update / Delete address the label by id alone.
  labels: {
    detail: (labelId: string) => `/labels/${labelId}`,
  },
  boards: {
    listByWorkspaceId: (workspaceId: string) =>
      `/workspaces/${workspaceId}/boards`,
    // WorkManagement.Boards.ListArchived / ListDeleted: boards that left the working set.
    archivedByWorkspaceId: (workspaceId: string) =>
      `/workspaces/${workspaceId}/boards/archived`,
    deletedByWorkspaceId: (workspaceId: string, spaceId?: string | null) =>
      `/workspaces/${workspaceId}/boards/deleted${spaceId ? `?spaceId=${encodeURIComponent(spaceId)}` : ""}`,
    detail: (boardId: string) => `/boards/${boardId}`,
    // WorkManagement.Boards.GetPeople: the people who can see the board (the pickers a Guest reads).
    people: (boardId: string) => `/boards/${boardId}/people`,
    // WorkManagement.Boards.Archive / Unarchive / Restore carry the board version the person saw.
    archive: (boardId: string) => `/boards/${boardId}/archive`,
    unarchive: (boardId: string) => `/boards/${boardId}/unarchive`,
    restore: (boardId: string) => `/boards/${boardId}/restore`,
    lifecycleImpact: (boardId: string) => `/boards/${boardId}/lifecycle-impact`,
    full: (boardId: string) => `/boards/${boardId}/full`,
    // WorkManagement.BoardItems.ListLane: the next page of a Status lane ("none" is the lane without a status).
    lane: (boardId: string, lane: string) =>
      `/boards/${boardId}/items/lanes/${lane}`,
    access: (boardId: string) => `/boards/${boardId}/access`,
    schema: (boardId: string) => `/boards/${boardId}/schema`,
    labels: (boardId: string) => `/boards/${boardId}/labels`,
    moveToSpace: (boardId: string) => `/boards/${boardId}/move-to-space`,
    // WorkManagement.Boards.GetMoveImpact: who gains and loses the board in another space (`?targetSpaceId=`).
    moveImpact: (boardId: string) => `/boards/${boardId}/move-impact`,
    // WorkManagement.Boards.Duplicate / GetDuplicatePreview (`?spaceId=`).
    duplicate: (boardId: string) => `/boards/${boardId}/duplicate`,
    duplicatePreview: (boardId: string) =>
      `/boards/${boardId}/duplicate-preview`,
    // WorkManagement.Imports.* (upload, preview, confirm, get, errors) and WorkManagement.Exports.* (create, list, summary, get, file).
    imports: (boardId: string) => `/boards/${boardId}/imports`,
    importPreview: (boardId: string, jobId: string) =>
      `/boards/${boardId}/imports/${jobId}/preview`,
    importConfirm: (boardId: string, jobId: string) =>
      `/boards/${boardId}/imports/${jobId}/confirm`,
    importJob: (boardId: string, jobId: string) =>
      `/boards/${boardId}/imports/${jobId}`,
    importErrors: (boardId: string, jobId: string) =>
      `/boards/${boardId}/imports/${jobId}/errors`,
    exports: (boardId: string) => `/boards/${boardId}/exports`,
    exportSummary: (boardId: string) => `/boards/${boardId}/exports/summary`,
    exportJob: (boardId: string, jobId: string) =>
      `/boards/${boardId}/exports/${jobId}`,
    exportFile: (boardId: string, jobId: string) =>
      `/boards/${boardId}/exports/${jobId}/file`,
    // WorkManagement.Boards.GetSharing / MakePrivate and the Board member writes.
    sharing: (boardId: string) => `/boards/${boardId}/sharing`,
    sharingPrivate: (boardId: string) => `/boards/${boardId}/sharing/private`,
    member: (boardId: string, userId: string) =>
      `/boards/${boardId}/members/${userId}`,
    memberRole: (boardId: string, userId: string) =>
      `/boards/${boardId}/members/${userId}/role`,
    // WorkManagement.Boards.Leave: ends the caller's own explicit membership.
    leave: (boardId: string) => `/boards/${boardId}/members/leave`,
  },
  // Workspaces.Onboarding.* (draft and getting-started card).
  // Workspaces.Workspaces.* routes under an Account.
  accounts: {
    workspaces: (accountId: string) => `/accounts/${accountId}/workspaces`,
    // Workspaces.Workspaces.ResolveSlug: anonymous, the address in the `slug` query.
    resolve: (accountId: string) => `/accounts/${accountId}/resolve`,
    workspaceSlugCheck: (accountId: string) =>
      `/accounts/${accountId}/workspaces/slug-check`,
    // Workspaces.Workspaces.GetDeletedWorkspaces: the "Recently deleted" list of the Owner.
    deletedWorkspaces: (accountId: string) =>
      `/accounts/${accountId}/workspaces/deleted`,
    // Accounts.ListMyAccounts: the Accounts the caller is an active member of.
    list: "/accounts",
    // Billing.AccountPlanLabel.Get: the plan name of an Account, for its Owner and Admin.
    planLabel: (accountId: string) =>
      `/accounts/${accountId}/billing/plan-label`,
    // Accounts.GetCurrentAccount: the current Account, the caller's Account role and its people.
    current: "/accounts/current",
    // Governance.Roles.List and Governance.Roles.Activity: custom roles and their changes.
    roles: "/accounts/roles",
    role: (roleId: string) => `/accounts/roles/${roleId}`,
    roleArchive: (roleId: string) => `/accounts/roles/${roleId}/archive`,
    roleUsage: (roleId: string) => `/accounts/roles/${roleId}/usage`,
    roleActivity: "/accounts/roles/activity",
    // Governance.Permissions.Catalog: every action a role can carry, with the built-in roles' defaults.
    permissionCatalog: "/permissions/catalog",
    // Accounts.Audit.List: renames, sign-in security and domain changes of the Account.
    audit: "/accounts/audit",
    // Accounts.GetSecurityPolicy / Accounts.SetMfaPolicy: the Account's MFA requirement (the X-Account-Id header names it).
    securityPolicy: "/accounts/security-policy",
    mfaPolicy: "/accounts/security-policy/mfa",
    // The Account's single sign-on (Owner only): the provider, the verified domains, the require switch.
    sso: "/accounts/security-policy/sso",
    ssoProvider: "/accounts/security-policy/sso/provider",
    ssoDomains: "/accounts/security-policy/sso/domains",
    ssoDomain: (domainId: string) =>
      `/accounts/security-policy/sso/domains/${domainId}`,
    ssoDomainVerify: (domainId: string) =>
      `/accounts/security-policy/sso/domains/${domainId}/verify`,
    ssoRequire: "/accounts/security-policy/sso/require",
    scim: "/accounts/security-policy/scim",
    scimToken: "/accounts/security-policy/scim/token",
    scimWorkspaces: "/accounts/security-policy/scim/workspaces",
    ssoDomainAutoJoin: (domainId: string) =>
      `/accounts/security-policy/sso/domains/${domainId}/auto-join`,
    // Accounts.Rename / Members / Invitations / Lifecycle / Region / Routes: the Account administration writes.
    rename: "/accounts/rename",
    legalName: "/accounts/legal-name",
    members: "/accounts/members",
    memberRole: (memberId: string) => `/accounts/members/${memberId}/role`,
    memberStatus: (memberId: string) => `/accounts/members/${memberId}/status`,
    memberTransfer: (memberId: string) =>
      `/accounts/members/${memberId}/transfer-ownership`,
    invitations: "/accounts/invitations",
    invitationRevoke: (invitationId: string) =>
      `/accounts/invitations/${invitationId}/revoke`,
    invitationAccept: "/accounts/invitations/accept",
    lifecycle: "/accounts/lifecycle",
    lifecycleClose: "/accounts/lifecycle/close",
    lifecycleReopen: "/accounts/lifecycle/reopen",
    region: "/accounts/region",
    routes: "/accounts/routes",
    routeChange: (routeId: string) => `/accounts/routes/${routeId}/change`,
  },
  onboarding: {
    draft: "/workspaces/onboarding-draft",
    gettingStarted: (workspaceId: string) =>
      `/workspaces/${workspaceId}/getting-started`,
    dismissGettingStarted: (workspaceId: string) =>
      `/workspaces/${workspaceId}/getting-started/dismiss`,
  },
  // Governance.ResourcePermissions.*: explicit grants on a resource kind.
  resourcePermissions: {
    list: (resourceType: string, resourceId: string) =>
      `/resources/${resourceType}/${resourceId}/permissions`,
    detail: (resourceType: string, resourceId: string, permissionId: string) =>
      `/resources/${resourceType}/${resourceId}/permissions/${permissionId}`,
  },
  // Resource invitations by email (Workspaces.Invitations.*): a guest of one Board or Page.
  resourceInvitations: {
    list: (resourceType: string, resourceId: string) =>
      `/resources/${resourceType}/${resourceId}/invitations`,
    detail: (resourceType: string, resourceId: string, invitationId: string) =>
      `/resources/${resourceType}/${resourceId}/invitations/${invitationId}`,
  },

  checklists: {
    detail: (checklistId: string) => `/checklists/${checklistId}`,
    items: (checklistId: string) => `/checklists/${checklistId}/items`,
    // WorkManagement.Checklists.Move
    move: (checklistId: string) => `/checklists/${checklistId}/move`,
  },
  checklistItems: {
    detail: (itemId: string) => `/checklist-items/${itemId}`,
    // WorkManagement.Checklists.ToggleItem
    toggle: (itemId: string) => `/checklist-items/${itemId}/toggle`,
    // WorkManagement.Checklists.MoveItem
    move: (itemId: string) => `/checklist-items/${itemId}/move`,
    // WorkManagement.Checklists.SetItemAssignee
    assignee: (itemId: string) => `/checklist-items/${itemId}/assignee`,
    // WorkManagement.Checklists.SetItemDue
    due: (itemId: string) => `/checklist-items/${itemId}/due`,
  },
  comments: {
    detail: (commentId: string) => `/comments/${commentId}`,
    // Collaboration.Comments.Resolve
    resolve: (commentId: string) => `/comments/${commentId}/resolve`,
    // Collaboration.Comments.Reopen
    reopen: (commentId: string) => `/comments/${commentId}/reopen`,
    // Collaboration.Comments.Restore: the author's undo, or a moderator bringing a comment back.
    restore: (commentId: string) => `/comments/${commentId}/restore`,
  },
  // Governance.ShareLinks.*: the links that open one resource (a page's public link is one of them).
  shareLinks: {
    forResource: (resourceKind: string, resourceId: string) =>
      `/resources/${encodeURIComponent(resourceKind)}/${resourceId}/share-links`,
    detail: (resourceKind: string, resourceId: string, linkId: string) =>
      `/resources/${encodeURIComponent(resourceKind)}/${resourceId}/share-links/${linkId}`,
    rotate: (resourceKind: string, resourceId: string, linkId: string) =>
      `/resources/${encodeURIComponent(resourceKind)}/${resourceId}/share-links/${linkId}/rotate`,
  },
  // Documents.PublicPages.Get: a page read through its public link token, with no sign-in.
  publicPages: {
    detail: (linkToken: string) =>
      `/public/pages/${encodeURIComponent(linkToken)}`,
  },
  notifications: {
    list: "/notifications",
    read: (id: string) => `/notifications/${id}/read`,
    // Collaboration.Inbox.ReadAll (workspace-scoped Inbox).
    readAll: (workspaceId: string) =>
      `/workspaces/${workspaceId}/inbox/read-all`,
    // Collaboration.Preferences.*: one person's choices, the same in every workspace.
    preferences: "/profile/notification-preferences",
  },
  // Chat.* (REST prefix /api/v1/workspaces/{workspaceId}/chat). A channel is a space: the same GUID.
  chat: {
    channels: (workspaceId: string) =>
      `/workspaces/${encodeURIComponent(workspaceId)}/chat/channels`,
    channel: (workspaceId: string, channelId: string) =>
      `/workspaces/${encodeURIComponent(workspaceId)}/chat/channels/${encodeURIComponent(channelId)}`,
    channelOrder: (workspaceId: string) =>
      `/workspaces/${encodeURIComponent(workspaceId)}/chat/channels/order`,
    channelsDeleted: (workspaceId: string) =>
      `/workspaces/${encodeURIComponent(workspaceId)}/chat/channels/deleted`,
    channelRestore: (workspaceId: string, channelId: string) =>
      `/workspaces/${encodeURIComponent(workspaceId)}/chat/channels/${encodeURIComponent(channelId)}/restore`,
    channelArchive: (workspaceId: string, channelId: string) =>
      `/workspaces/${encodeURIComponent(workspaceId)}/chat/channels/${encodeURIComponent(channelId)}/archive`,
    channelMembers: (workspaceId: string, channelId: string) =>
      `/workspaces/${encodeURIComponent(workspaceId)}/chat/channels/${encodeURIComponent(channelId)}/members`,
    channelJoin: (workspaceId: string, channelId: string) =>
      `/workspaces/${encodeURIComponent(workspaceId)}/chat/channels/${encodeURIComponent(channelId)}/members/me`,
    channelMember: (workspaceId: string, channelId: string, userId: string) =>
      `/workspaces/${encodeURIComponent(workspaceId)}/chat/channels/${encodeURIComponent(channelId)}/members/${encodeURIComponent(userId)}`,
    channelMemberRole: (
      workspaceId: string,
      channelId: string,
      userId: string,
    ) =>
      `/workspaces/${encodeURIComponent(workspaceId)}/chat/channels/${encodeURIComponent(channelId)}/members/${encodeURIComponent(userId)}/role`,
    channelGroups: (workspaceId: string) =>
      `/workspaces/${encodeURIComponent(workspaceId)}/chat/channel-groups`,
    channelGroup: (workspaceId: string, groupId: string) =>
      `/workspaces/${encodeURIComponent(workspaceId)}/chat/channel-groups/${encodeURIComponent(groupId)}`,
    messages: (workspaceId: string, spaceId: string) =>
      `/workspaces/${encodeURIComponent(workspaceId)}/chat/spaces/${encodeURIComponent(spaceId)}/messages`,
    message: (workspaceId: string, messageId: string) =>
      `/workspaces/${encodeURIComponent(workspaceId)}/chat/messages/${encodeURIComponent(messageId)}`,
    unread: (workspaceId: string) =>
      `/workspaces/${encodeURIComponent(workspaceId)}/chat/me/unread`,
    markRead: (workspaceId: string, spaceId: string) =>
      `/workspaces/${encodeURIComponent(workspaceId)}/chat/spaces/${encodeURIComponent(spaceId)}/read`,
    markUnreadFrom: (workspaceId: string, spaceId: string) =>
      `/workspaces/${encodeURIComponent(workspaceId)}/chat/spaces/${encodeURIComponent(spaceId)}/unread-from`,
    markAllRead: (workspaceId: string) =>
      `/workspaces/${encodeURIComponent(workspaceId)}/chat/me/read-all`,
    notificationLevel: (workspaceId: string, spaceId: string) =>
      `/workspaces/${encodeURIComponent(workspaceId)}/chat/spaces/${encodeURIComponent(spaceId)}/notification-level`,
    /** Threads: GET reads a thread's replies, POST replies in it (the root message id). */
    threadReplies: (workspaceId: string, rootId: string) =>
      `/workspaces/${encodeURIComponent(workspaceId)}/chat/messages/${encodeURIComponent(rootId)}/replies`,
    threadFollow: (workspaceId: string, threadId: string) =>
      `/workspaces/${encodeURIComponent(workspaceId)}/chat/threads/${encodeURIComponent(threadId)}/follow`,
    threadRead: (workspaceId: string, threadId: string) =>
      `/workspaces/${encodeURIComponent(workspaceId)}/chat/threads/${encodeURIComponent(threadId)}/read`,
    followedThreads: (workspaceId: string) =>
      `/workspaces/${encodeURIComponent(workspaceId)}/chat/me/threads`,
    /** GET lists the people a message in the space can mention, and whether the caller may broadcast. */
    spaceMentionables: (workspaceId: string, spaceId: string) =>
      `/workspaces/${encodeURIComponent(workspaceId)}/chat/spaces/${encodeURIComponent(spaceId)}/mentionables`,
    /** Files of a message: GET lists them, POST (multipart, streamed) attaches one to the caller's own message. */
    messageAttachments: (workspaceId: string, messageId: string) =>
      `/workspaces/${encodeURIComponent(workspaceId)}/chat/messages/${encodeURIComponent(messageId)}/attachments`,
    /** DELETE removes one file of the caller's own message. */
    messageAttachment: (
      workspaceId: string,
      messageId: string,
      attachmentId: string,
    ) =>
      `/workspaces/${encodeURIComponent(workspaceId)}/chat/messages/${encodeURIComponent(messageId)}/attachments/${encodeURIComponent(attachmentId)}`,
    /** GET streams the bytes (permission checked on every request). */
    messageAttachmentContent: (
      workspaceId: string,
      messageId: string,
      attachmentId: string,
    ) =>
      `/workspaces/${encodeURIComponent(workspaceId)}/chat/messages/${encodeURIComponent(messageId)}/attachments/${encodeURIComponent(attachmentId)}/content`,
    /** POST declares a two-step upload (pre-signed PUT) of one file of the caller's own message. */
    messageAttachmentUploads: (workspaceId: string, messageId: string) =>
      `/workspaces/${encodeURIComponent(workspaceId)}/chat/messages/${encodeURIComponent(messageId)}/attachments/uploads`,
    /** POST commits a two-step upload once its bytes are stored. */
    messageAttachmentUploadCommit: (
      workspaceId: string,
      messageId: string,
      uploadId: string,
    ) =>
      `/workspaces/${encodeURIComponent(workspaceId)}/chat/messages/${encodeURIComponent(messageId)}/attachments/uploads/${encodeURIComponent(uploadId)}/commit`,
    /** GET issues a short-lived pre-signed download URL for one file of a message. */
    messageAttachmentUrl: (
      workspaceId: string,
      messageId: string,
      attachmentId: string,
    ) =>
      `/workspaces/${encodeURIComponent(workspaceId)}/chat/messages/${encodeURIComponent(messageId)}/attachments/${encodeURIComponent(attachmentId)}/url`,
    /** GET resolves the preview of a Board item or Page link (query: `url`, or `kind` with `resourceId`). */
    linkResolve: (workspaceId: string) =>
      `/workspaces/${encodeURIComponent(workspaceId)}/chat/links/resolve`,
    /** A channel's link to a Board or Page: PUT sets it, DELETE (expectedVersion in the query) clears it. */
    channelLink: (workspaceId: string, channelId: string) =>
      `/workspaces/${encodeURIComponent(workspaceId)}/chat/channels/${encodeURIComponent(channelId)}/link`,
    /** GET lists the channels the caller can see that are linked to one resource (query: `kind` and `id`). */
    linkedChannels: (workspaceId: string) =>
      `/workspaces/${encodeURIComponent(workspaceId)}/chat/links/linked-channels`,
    /** Pins: PUT pins a message and DELETE unpins it (the message id). */
    messagePin: (workspaceId: string, messageId: string) =>
      `/workspaces/${encodeURIComponent(workspaceId)}/chat/messages/${encodeURIComponent(messageId)}/pin`,
    spacePins: (workspaceId: string, spaceId: string) =>
      `/workspaces/${encodeURIComponent(workspaceId)}/chat/spaces/${encodeURIComponent(spaceId)}/pins`,
    /** Channel permission overrides: GET reads, PUT replaces the set, DELETE (expectedVersion in the query) clears it. */
    channelPermissions: (workspaceId: string, channelId: string) =>
      `/workspaces/${encodeURIComponent(workspaceId)}/chat/channels/${encodeURIComponent(channelId)}/permissions`,
    /** The Workspace retention rule: GET reads it, PUT sets it (Owner only, expectedVersion in the body). */
    retention: (workspaceId: string) =>
      `/workspaces/${encodeURIComponent(workspaceId)}/chat/retention`,
    /** Exports of a person's chat data: POST asks for one. */
    exports: (workspaceId: string) =>
      `/workspaces/${encodeURIComponent(workspaceId)}/chat/exports`,
    /** One export: its status. */
    chatExport: (workspaceId: string, exportId: string) =>
      `/workspaces/${encodeURIComponent(workspaceId)}/chat/exports/${encodeURIComponent(exportId)}`,
    /** The export file, read with the session (permission checked on every request). */
    chatExportContent: (workspaceId: string, exportId: string) =>
      `/workspaces/${encodeURIComponent(workspaceId)}/chat/exports/${encodeURIComponent(exportId)}/content`,
    /** Message search: GET with q and the filters in the query string (the caller's readable spaces only). */
    search: (workspaceId: string) =>
      `/workspaces/${encodeURIComponent(workspaceId)}/chat/search`,
    /** POST removes another person's message as a moderator (the reason goes to the Audit record). */
    messageModeration: (workspaceId: string, messageId: string) =>
      `/workspaces/${encodeURIComponent(workspaceId)}/chat/messages/${encodeURIComponent(messageId)}/moderation`,
    /** Reactions: PUT adds and DELETE removes the caller's palette emoji; GET lists who reacted. */
    messageReaction: (workspaceId: string, messageId: string, kind: string) =>
      `/workspaces/${encodeURIComponent(workspaceId)}/chat/messages/${encodeURIComponent(messageId)}/reactions/${encodeURIComponent(kind)}`,
    messageReactors: (workspaceId: string, messageId: string) =>
      `/workspaces/${encodeURIComponent(workspaceId)}/chat/messages/${encodeURIComponent(messageId)}/reactions`,
    /** Conversations: GET lists the caller's direct and group conversations, POST starts one. */
    conversations: (workspaceId: string) =>
      `/workspaces/${encodeURIComponent(workspaceId)}/chat/conversations`,
    /** POST adds people to a group conversation. */
    conversationParticipants: (workspaceId: string, conversationId: string) =>
      `/workspaces/${encodeURIComponent(workspaceId)}/chat/conversations/${encodeURIComponent(conversationId)}/participants`,
    /** DELETE leaves a group conversation. */
    conversationLeave: (workspaceId: string, conversationId: string) =>
      `/workspaces/${encodeURIComponent(workspaceId)}/chat/conversations/${encodeURIComponent(conversationId)}/participants/me`,
    /** PUT hides or shows a conversation in the caller's list. */
    conversationVisibility: (workspaceId: string, conversationId: string) =>
      `/workspaces/${encodeURIComponent(workspaceId)}/chat/conversations/${encodeURIComponent(conversationId)}/visibility`,
    /** PUT blocks or unblocks a person for the caller. */
    blocks: (workspaceId: string) =>
      `/workspaces/${encodeURIComponent(workspaceId)}/chat/me/blocks`,
    /** POST starts a call in a space (Idempotency-Key); GET lists the space's call history. */
    spaceCalls: (workspaceId: string, spaceId: string) =>
      `/workspaces/${encodeURIComponent(workspaceId)}/chat/spaces/${encodeURIComponent(spaceId)}/calls`,
    /** GET the ringing or active call of a space (204 when none). */
    spaceActiveCall: (workspaceId: string, spaceId: string) =>
      `/workspaces/${encodeURIComponent(workspaceId)}/chat/spaces/${encodeURIComponent(spaceId)}/calls/active`,
    /** POST answer, decline, cancel, end, join or leave a call; PUT `participants/me` sets the caller's media state. */
    callAction: (workspaceId: string, callId: string, action: string) =>
      `/workspaces/${encodeURIComponent(workspaceId)}/chat/calls/${encodeURIComponent(callId)}/${action}`,
  },

  boardGroups: {
    create: (boardId: string) => `/boards/${boardId}/groups`,
    detail: (groupId: string) => `/board-groups/${groupId}`,
    duplicate: (groupId: string) => `/board-groups/${groupId}/duplicate`,
    move: (groupId: string) => `/board-groups/${groupId}/move`,
    archive: (groupId: string) => `/board-groups/${groupId}/archive`,
    unarchive: (groupId: string) => `/board-groups/${groupId}/unarchive`,
  },
  // Integrations.Calendar.ListItemLinks / PushItem: how the workspace's calendar bindings stand to one item, and writing the item to one.
  calendarItems: {
    links: (workspaceId: string, itemId: string) =>
      `/workspaces/${encodeURIComponent(workspaceId)}/calendar/items/${encodeURIComponent(itemId)}/links`,
    push: (workspaceId: string, itemId: string) =>
      `/workspaces/${encodeURIComponent(workspaceId)}/calendar/items/${encodeURIComponent(itemId)}/push`,
  },
  // WorkManagement.Approvals.Decide / Cancel: answering and withdrawing an approval request.
  approvals: {
    decision: (workspaceId: string, requestId: string) =>
      `/workspaces/${workspaceId}/approvals/${requestId}/decision`,
    cancel: (requestId: string) => `/approvals/${requestId}/cancel`,
  },
  boardItems: {
    create: (boardId: string) => `/boards/${boardId}/items`,
    bulk: (boardId: string) => `/boards/${boardId}/items/bulk`,
    detail: (itemId: string) => `/board-items/${itemId}`,
    // WorkManagement.BoardItems.ResolveKey: an item by its key on the board, or the old key it kept after a move.
    byKey: (boardId: string, key: string) =>
      `/boards/${boardId}/items/by-key/${encodeURIComponent(key)}`,
    move: (itemId: string) => `/board-items/${itemId}/move`,
    linkPage: (itemId: string) => `/board-items/${itemId}/link-page`,
    // WorkManagement.BoardItems.UnlinkPage / ListLinkedPages: one page's link, and the pages the caller may see.
    unlinkPage: (itemId: string, pageId: string) =>
      `/board-items/${itemId}/link-page/${pageId}`,
    linkedPages: (itemId: string) => `/board-items/${itemId}/linked-pages`,
    // Collaboration.ReadStates.GetBoardItemReadState / MarkBoardItemCommentsRead.
    readState: (itemId: string) => `/board-items/${itemId}/read-state`,
    duplicate: (itemId: string) => `/board-items/${itemId}/duplicate`,
    archive: (itemId: string) => `/board-items/${itemId}/archive`,
    unarchive: (itemId: string) => `/board-items/${itemId}/unarchive`,
    // WorkManagement.BoardItems.Trash / .Archived: the board's deleted and archived items, a page at a time.
    trash: (boardId: string) => `/boards/${boardId}/items/trash`,
    archived: (boardId: string) => `/boards/${boardId}/items/archived`,
    restore: (itemId: string) => `/board-items/${itemId}/restore`,
    // WorkManagement.BoardItems.ListLinks / CreateLink / DeleteLink: the links of an item, seen from the item.
    links: (itemId: string) => `/board-items/${itemId}/links`,
    link: (itemId: string, linkId: string) =>
      `/board-items/${itemId}/links/${linkId}`,
    // WorkManagement.Approvals.ListForItem / RequestForItem.
    approvalRequests: (itemId: string) =>
      `/board-items/${itemId}/approval-requests`,
    complete: (itemId: string) => `/board-items/${itemId}/complete`,
    reopen: (itemId: string) => `/board-items/${itemId}/reopen`,
    moveToBoard: (itemId: string) => `/board-items/${itemId}/move-to-board`,
    remind: (itemId: string) => `/board-items/${itemId}/remind`,
    // Collaboration.Watchers.GetBoardItemFollowing / FollowBoardItem / UnfollowBoardItem.
    following: (itemId: string) => `/board-items/${itemId}/following`,
    status: (itemId: string) => `/board-items/${itemId}/status`,
    fieldValues: (itemId: string) => `/board-items/${itemId}/field-values`,
    fieldValue: (itemId: string, fieldId: string) =>
      `/board-items/${itemId}/values/${fieldId}`,
    comments: (itemId: string) => `/board-items/${itemId}/comments`,
    commentsPage: (itemId: string) => `/board-items/${itemId}/comments/page`,
    mentionSuggestions: (itemId: string) =>
      `/board-items/${itemId}/mention-suggestions`,
    attachments: (itemId: string) => `/board-items/${itemId}/attachments`,
    attachment: (itemId: string, attachmentId: string) =>
      `/board-items/${itemId}/attachments/${attachmentId}`,
    attachmentFiles: (itemId: string) =>
      `/board-items/${itemId}/attachments/files`,
    attachmentContent: (itemId: string, attachmentId: string) =>
      `/board-items/${itemId}/attachments/${attachmentId}/content`,
    activity: (itemId: string) => `/board-items/${itemId}/activity`,
    checklists: (itemId: string) => `/board-items/${itemId}/checklists`,
    labels: (itemId: string) => `/board-items/${itemId}/labels`,
    label: (itemId: string, labelId: string) =>
      `/board-items/${itemId}/labels/${labelId}`,
    assignees: (itemId: string) => `/board-items/${itemId}/assignees`,
    assignee: (itemId: string, userId: string) =>
      `/board-items/${itemId}/assignees/${userId}`,
  },
  boardFields: {
    create: (boardId: string) => `/boards/${boardId}/fields`,
    detail: (boardId: string, fieldId: string) =>
      `/boards/${boardId}/fields/${fieldId}`,
    move: (boardId: string, fieldId: string) =>
      `/boards/${boardId}/fields/${fieldId}/move`,
    // WorkManagement.BoardFields.Deleted / .Restore: a deleted field is kept 30 days.
    deleted: (boardId: string) => `/boards/${boardId}/fields/deleted`,
    restore: (boardId: string, fieldId: string) =>
      `/boards/${boardId}/fields/${fieldId}/restore`,
    options: (boardId: string, fieldId: string) =>
      `/boards/${boardId}/fields/${fieldId}/options`,
    option: (boardId: string, fieldId: string, optionId: string) =>
      `/boards/${boardId}/fields/${fieldId}/options/${optionId}`,
    // WorkManagement.BoardFields.PreviewFormula: a draft formula or rollup evaluated on one item, never saved.
    previewFormula: (
      boardId: string,
      itemId: string,
      draft:
        | { expression: string }
        | { rollupFunction: string; rollupFieldId?: string | null },
    ) =>
      `/boards/${boardId}/fields/preview-formula?itemId=${itemId}&${
        "expression" in draft
          ? `expression=${encodeURIComponent(draft.expression)}`
          : `rollupFunction=${draft.rollupFunction}${draft.rollupFieldId ? `&rollupFieldId=${draft.rollupFieldId}` : ""}`
      }`,
  },
  // WorkManagement.SavedFilters.*: listed and created per board, changed by filter id.
  savedFilters: {
    forBoard: (boardId: string) => `/boards/${boardId}/saved-filters`,
    detail: (filterId: string) => `/saved-filters/${filterId}`,
    rename: (filterId: string) => `/saved-filters/${filterId}/rename`,
    visibility: (filterId: string) => `/saved-filters/${filterId}/visibility`,
    restore: (filterId: string) => `/saved-filters/${filterId}/restore`,
  },
  // WorkManagement.Forms.*: listed and created per board, changed by form id; a response is changed by its own id.
  forms: {
    forBoard: (boardId: string) => `/boards/${boardId}/forms`,
    detail: (formId: string) => `/forms/${formId}`,
    publish: (formId: string) => `/forms/${formId}/publish`,
    close: (formId: string) => `/forms/${formId}/close`,
    restore: (formId: string) => `/forms/${formId}/restore`,
    questions: (formId: string) => `/forms/${formId}/questions`,
    question: (formId: string, questionId: string) =>
      `/forms/${formId}/questions/${questionId}`,
    publicAccess: (formId: string) => `/forms/${formId}/public-access`,
    submissions: (formId: string) => `/forms/${formId}/submissions`,
    submissionsPage: (formId: string) => `/forms/${formId}/submissions/page`,
    submissionCounts: (formId: string) => `/forms/${formId}/submissions/counts`,
    submission: (submissionId: string) => `/form-submissions/${submissionId}`,
    process: (submissionId: string) =>
      `/form-submissions/${submissionId}/process`,
    reject: (submissionId: string) =>
      `/form-submissions/${submissionId}/reject`,
    spam: (submissionId: string) => `/form-submissions/${submissionId}/spam`,
    reopen: (submissionId: string) =>
      `/form-submissions/${submissionId}/reopen`,
  },
  // WorkManagement.PublicForms.*: the anonymous face of a public form, addressed by its key alone.
  publicForms: {
    detail: (publicKey: string) =>
      `/public/forms/${encodeURIComponent(publicKey)}`,
    submissions: (publicKey: string) =>
      `/public/forms/${encodeURIComponent(publicKey)}/submissions`,
  },
  // WorkManagement.BoardPreferences.*: a member's personal state of one view of a board.
  boardPreferences: {
    forView: (boardId: string, viewId: string) =>
      `/boards/${boardId}/preferences/${viewId}`,
  },
  boardViews: {
    detail: (boardId: string) => `/boards/${boardId}/views`,
    saved: (boardId: string) => `/boards/${boardId}/views/saved`,
    view: (boardId: string, viewId: string) =>
      `/boards/${boardId}/views/${viewId}`,
  },
};

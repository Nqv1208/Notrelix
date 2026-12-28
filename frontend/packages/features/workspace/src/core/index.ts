/**
 * @notrelix/feature-workspace — Workspace core types and API contracts.
 *
 * Framework-neutral: no React, no DOM, no Next.js.
 */

export type {
  WorkspaceViewType,
  WorkspaceViewVisibility,
  WorkspaceRole,
  WorkspaceMembershipStatus,
  WorkspaceMember,
  WorkspaceInvitationState,
  PendingInvitation,
  WorkspaceInvitation,
  AccountStatus,
  WorkspaceSummary,
  WorkspaceViewTarget,
  WorkspaceViewConfig,
  WorkspaceView,
  WorkspaceFavorite,
  WorkspaceRecentItem,
  WorkspaceActivityItem,
  WorkspaceSnapshot,
  CreateWorkspaceViewInput,
  UpdateWorkspaceViewInput,
  CreateWorkspaceInput,
  UpdateWorkspaceInput,
  UpdateWorkspaceProfileInput,
  WorkspaceFigures,
  WorkspaceSettings,
  CreateWorkspaceInvitationInput,
  InvitationEntryRefusalReason,
  TeamReference,
  TeamReferencesRefusal,
} from "./types/workspace";

export {
  createWorkspaceService,
  createWorkspaceSettingsService,
  parseWorkspaceSettings,
  parseWorkspaceSummary,
  type WorkspaceApiClient,
  type WorkspaceEndpoints,
  type WorkspaceSettingsEndpoints,
  type WorkspaceSettingsService,
} from "./api/workspace.service";
export {
  createMembersService,
  parseMembers,
  type MembersService,
} from "./api/members.service";
export {
  createInvitationsService,
  createWorkspaceInvitationsService,
  parseInvitations,
  parseInviteManyOutcomes,
  parsePendingInvitations,
  PENDING_INVITATION_EXISTS_CODE,
  type AcceptedInvitation,
  type InvitationsEndpoints,
  type InviteManyOutcome,
  type WorkspaceInvitationsEndpoints,
  type WorkspaceInvitationsService,
} from "./api/invitations.service";
export { createViewsService } from "./api/views.service";
export {
  createWorkspaceAddressService,
  type WorkspaceAddressEndpoints,
  type WorkspaceAddressResolution,
  type WorkspaceAddressService,
} from "./api/workspace-address.service";
export {
  createActivityService,
  parseActivityPage,
  type ActivityEndpoints,
  type WorkspaceActivityEntry,
  type WorkspaceActivityPage,
} from "./api/activity.service";
export {
  createSpacesService,
  parseSpaceMembers,
  SPACE_MEMBERS_TAB_PAGE_SIZE,
  parseSpaceTree,
  type CreateSpaceInput,
  type MoveSpaceInput,
  type SpaceDetailsInput,
  type SpaceMembersPageQuery,
  type SpaceMembersPageResult,
  type SpacesApiClient,
  type SpacesEndpoints,
  type SpacesService,
} from "./api/spaces.service";
export {
  createTeamsService,
  parseTeamList,
  parseTeamMembers,
  type TeamsEndpoints,
  type TeamsService,
} from "./api/teams.service";
export {
  createNavigationService,
  type NavigationApiClient,
  type NavigationEndpoints,
  type NavigationService,
} from "./api/navigation.service";

export * from "./model/selectors";
export * from "./model/workspace-views";
export * from "./rules/workspace-rules";
export * from "./model/navigation";
export * from "./model/breadcrumb";
export * from "./model/shortcuts";
export * from "./model/errors";
export * from "./model/members";
export * from "./model/my-work";
export * from "./model/library";
export * from "./model/spaces";
export * from "./model/teams";
export * from "./model/command-palette";

export {
  INBOX_CHANGED_EVENT,
  INBOX_PAGE_LIMIT,
  inboxListUrl,
  inboxPath,
  toInboxDto,
  toInboxSummary,
  type InboxBundleChildDto,
  type InboxDto,
  type InboxEntryDto,
  type InboxListView,
  type InboxPersonDto,
  type InboxSummaryDto,
  type InboxTargetDto,
  type InboxTypeDto,
  type WorkspaceInboxResponse,
} from "./inbox/inbox-feed";

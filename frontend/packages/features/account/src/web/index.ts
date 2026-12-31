/**
 * @notrelix/features-account — Web hooks and components.
 */

export { createUseUpdateProfile } from "./hooks/use-update-profile";
export { createUseProfile } from "./query/hooks/use-profile";
export { createUseCurrentAccount } from "./query/hooks/use-current-account";
export { createUseAccountAdminOverview } from "./query/hooks/use-account-admin-overview";
export { createUseAccountAudit } from "./query/hooks/use-account-audit";
export {
  createUseAccountRoles,
  createUseRoleArchive,
  createUseRoleUsage,
  createUseRoleSave,
  type RoleArchiveInput,
  type RoleSaveInput,
} from "./query/hooks/use-account-roles";
export {
  createUsePreferences,
  isPreferencesConflict,
} from "./query/hooks/use-preferences";
export { createUseSecurity } from "./query/hooks/use-security";
export { createUseAccountWorkspaces } from "./query/hooks/use-account-workspaces";
export {
  createUseCreateAccount,
  createUseMyAccounts,
} from "./query/hooks/use-my-accounts";
export { createUseAccountPlanLabels } from "./query/hooks/use-account-plan-labels";
export {
  useOpenAccount,
  type OpenAccountRefusal,
} from "./query/hooks/use-open-account";

export { accountAccountsCatalog } from "./accounts/account-accounts.catalog";
export {
  accountAccountsCopy,
  type AccountAccountsCopy,
} from "./accounts/account-accounts.copy";
export { useAccountAccountsCopy } from "./accounts/use-account-accounts-copy";
export {
  AccountAccountsSurface,
  type AccountAccountsSurfaceProps,
  type AccountCreateState,
} from "./accounts/account-accounts-surface";
export { createUseProfilePhoto } from "./query/hooks/use-profile-photo";

export { accountProfileCatalog } from "./profile/account-profile.catalog";
export {
  accountProfileCopy,
  type AccountProfileCopy,
} from "./profile/account-profile.copy";
export { useAccountProfileCopy } from "./profile/use-account-profile-copy";
export {
  AccountProfileSurface,
  type AccountProfileData,
  type AccountProfileSurfaceProps,
  type AccountProfileValues,
} from "./profile/account-profile-surface";
export {
  pluralCopy,
  type AccountFormatters,
  type AccountSaveStatus,
  type AccountSection,
} from "./shared/account-surface-model";
export { accountNavCatalog } from "./nav/account-nav.catalog";
export { accountNavCopy, type AccountNavCopy } from "./nav/account-nav.copy";
export { useAccountNavCopy } from "./nav/use-account-nav-copy";

export { accountAppearanceCatalog } from "./appearance/account-appearance.catalog";
export {
  accountAppearanceCopy,
  type AccountAppearanceCopy,
} from "./appearance/account-appearance.copy";
export { useAccountAppearanceCopy } from "./appearance/use-account-appearance-copy";
export {
  AccountAppearanceSurface,
  type AccountAppearanceSurfaceProps,
  type AccountSidebarPreference,
} from "./appearance/account-appearance-surface";
export type { AccountLocale } from "./shared/account-surface-model";

export { accountTokensCatalog } from "./tokens/account-tokens.catalog";
export {
  accountTokensCopy,
  type AccountTokensCopy,
} from "./tokens/account-tokens.copy";
export { useAccountTokensCopy } from "./tokens/use-account-tokens-copy";
export {
  AccountTokensSurface,
  type AccountTokensIssueFlow,
  type AccountTokensSurfaceProps,
} from "./tokens/account-tokens-surface";
export { createUseApiTokens } from "./query/hooks/use-api-tokens";

export { accountSecurityCatalog } from "./security/account-security.catalog";
export {
  accountSecurityCopy,
  type AccountSecurityCopy,
} from "./security/account-security.copy";
export { useAccountSecurityCopy } from "./security/use-account-security-copy";
export {
  AccountProvidersSurface,
  type AccountProvidersFlow,
  type AccountProvidersSurfaceProps,
} from "./providers/account-providers-surface";
export {
  AccountEmailSurface,
  type AccountEmailFlow,
  type AccountEmailSurfaceProps,
} from "./email/account-email-surface";
export {
  AccountSecuritySurface,
  relativeAge,
  type AccountActivityView,
  type AccountPasswordError,
  type AccountPasswordSubmission,
  type AccountSecurityData,
  type AccountSecurityFlow,
  type AccountSecuritySurfaceProps,
  type AccountSessionView,
} from "./security/account-security-surface";
export {
  AccountSsoPanel,
  type AccountSsoActions,
  type AccountSsoPanelProps,
  type AccountSsoState,
  type SsoResult,
} from "./security/account-sso-panel";
export { AccountSsoSection } from "./security/account-sso-section";
export { AccountScimSection } from "./security/account-scim-section";

export { accountNotificationsCatalog } from "./notifications/account-notifications.catalog";
export {
  accountNotificationsCopy,
  type AccountNotificationsCopy,
} from "./notifications/account-notifications.copy";
export { useAccountNotificationsCopy } from "./notifications/use-account-notifications-copy";
export {
  AccountNotificationsSurface,
  NOTIFICATION_CHANNELS,
  NOTIFICATION_EVENTS,
  type AccountChannelChoice,
  type AccountNotificationChannel,
  type AccountNotificationEvent,
  type AccountNotificationsState,
  type AccountNotificationsSurfaceProps,
  type AccountNotificationValues,
} from "./notifications/account-notifications-surface";

export { accountWorkspacesCatalog } from "./workspaces/account-workspaces.catalog";
export {
  accountWorkspacesCopy,
  type AccountWorkspacesCopy,
} from "./workspaces/account-workspaces.copy";
export { useAccountWorkspacesCopy } from "./workspaces/use-account-workspaces-copy";
export {
  workspacesHomeCopy,
  type WorkspacesHomeCopy,
} from "./workspaces/workspaces-home.copy";
export { useWorkspacesHomeCopy } from "./workspaces/use-workspaces-home-copy";
export {
  WorkspacesHomeSurface,
  type WorkspacesHomeSurfaceProps,
} from "./workspaces/workspaces-home-surface";
export {
  AccountWorkspacesSurface,
  type AccountWorkspaceTone,
  type AccountWorkspaceView,
  type DeletedWorkspaceView,
  type AccountWorkspacesSurfaceProps,
} from "./workspaces/account-workspaces-surface";

export {
  AccountFrame,
  type AccountFrameLink,
  type AccountFrameProps,
  type AccountTab,
} from "./frame/account-frame";

export { accountAdminCatalog } from "./admin/account-admin.catalog";
export {
  accountAdminCopy,
  type AccountAdminCopy,
} from "./admin/account-admin.copy";
export { useAccountAdminCopy } from "./admin/use-account-admin-copy";
export {
  AccountRolesSurface,
  type AccountRolesState,
  type AccountRolesSurfaceProps,
  type PermissionWords,
} from "./admin/account-roles-surface";
export {
  AccountRoleEditorSurface,
  type AccountRoleEditorSurfaceProps,
  type RoleEditorState,
} from "./admin/account-role-editor-surface";
export {
  RoleUsagePanel,
  type RoleUsagePanelProps,
} from "./admin/account-role-usage-panel";
export {
  AccountAdminSurface,
  accountAdminStateOf,
  type AccountAdminLinks,
  type AccountAdminState,
  type AccountAdminSurfaceProps,
} from "./admin/account-admin-surface";
export {
  AccountAuditSurface,
  type AccountAuditState,
  type AccountAuditSurfaceProps,
} from "./admin/account-audit-surface";

export { AccountGeneralSurface } from "./admin/account-general-surface";
export {
  AccountPeopleSurface,
  type AccountPeopleSurfaceProps,
} from "./admin/account-people-surface";
export { AccountRegionSurface } from "./admin/account-region-surface";
export { AccountRoutesSurface } from "./admin/account-routes-surface";
export {
  AccountDangerSurface,
  type AccountDangerSurfaceProps,
} from "./admin/account-danger-surface";
export {
  AccountInvitationAcceptSurface,
  type AccountInvitationAcceptSurfaceProps,
} from "./admin/account-invitation-accept-surface";
export type { AdministrationProps } from "./admin/account-administration-kit";

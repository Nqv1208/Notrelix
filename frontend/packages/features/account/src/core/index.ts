/**
 * @notrelix/feature-account — Account core types.
 *
 * Framework-neutral: no React, no DOM.
 */

export type {
  AccountActivityEntry,
  AccountActivityPage,
  AccountActivityType,
  AccountApiToken,
  AccountApiTokenPage,
  AccountApiTokenRevokedReason,
  AccountTokenScope,
  AccountLeaveFailure,
  AccountPhotoFailure,
  AccountWorkspaceEntry,
  AccountWorkspaceRole,
  AccountDeviceKind,
  AccountPreferences,
  AccountPreferencesPatch,
  AccountSecuritySummary,
  AccountSession,
  AccountTheme,
  MyMemberProfile,
  StepUpFactor,
  StepUpPurpose,
  StepUpTarget,
  StepUpRequirement,
  TwoFactorActivation,
  TwoFactorEnrollment,
  UserProfile,
  AccountAdminChange,
  AccountAdminChangeKind,
  AccountAuditArea,
  AccountAuditCursor,
  AccountAuditEntry,
  AccountAuditPage,
  AccountAuditWindow,
} from "./types/account";

export {
  AVATAR_MAX_BYTES,
  checkAvatarFile,
  createAccountService,
  leaveFailureOf,
  photoFailureOf,
  toWorkspaceEntry,
  describeDevice,
  type AccountApiClient,
  type AccountEndpoints,
  type AccountService,
} from "./api/account.service";

export {
  PHONE_MAX_DIGITS,
  PHONE_MIN_DIGITS,
  checkPhone,
  phoneForSave,
  type PhoneCheck,
} from "./phone";

export {
  PASSWORD_MIN_LENGTH,
  checkNewPassword,
  passwordChangeFailureOf,
  type NewPasswordProblem,
  type PasswordChangeFailure,
} from "./password";

export {
  parseSsoDomain,
  parseSsoProviderSaved,
  parseSsoSettings,
  ssoFailureOf,
  type SsoDomain,
  type SsoDomainStatus,
  type SsoFailure,
  type SsoProvider,
  type SsoProviderInput,
  type SsoProviderSaved,
  type SsoProviderStatus,
  type SsoSettings,
} from "./sso";
export {
  parseScimSettings,
  parseScimToken,
  type ScimSettings,
  type ScimToken,
  type ScimWorkspaceRole,
} from "./scim";

export {
  BUILT_IN_ROLES,
  ROLE_BASES,
  ROLE_NAME_MAX,
  actionRule,
  archiveTargetLock,
  parseRoleUsage,
  type RoleHolder,
  type RoleUsage,
  grantedActions,
  moveDifference,
  roleArchiveFailureOf,
  type ArchiveDestination,
  type ArchiveTargetLock,
  type RoleArchiveFailure,
  baseHolds,
  draftProblems,
  groupByArea,
  isOn,
  roleSaveFailureOf,
  toggleAction,
  type ActionRule,
  type RoleDraft,
  type RoleDraftProblem,
  type RoleSaveFailure,
  parseCustomRoles,
  parsePermissionCatalog,
  type BuiltInRole,
  type CustomRole,
  type CustomRoleStatus,
  type PermissionCatalogAction,
  type PermissionLevel,
  type RoleBaselineCell,
} from "./roles";

export * from "./administration";
export * from "./my-accounts";

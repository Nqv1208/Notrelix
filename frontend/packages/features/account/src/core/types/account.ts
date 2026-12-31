/** The signed-in person (`Identity.Auth.GetCurrentUser`, `UserDto`). */
export interface UserProfile {
  id: string;
  email: string;
  name: string;
  avatarUrl: string | null;
}

export type AccountTheme = "light" | "dark" | "system";

/**
 * The person's own preferences (`Identity.Profile.*Preferences`): locale, time
 * zone, theme and phone. `version` is what the next save quotes as
 * `expectedVersion` (0 before the first save). Date format, sidebar and default
 * view are client-side presentation and not part of this contract.
 */
export interface AccountPreferences {
  readonly locale: string;
  readonly timezone: string;
  readonly theme: AccountTheme;
  /** E.164, or `""` when none. */
  readonly phone: string;
  readonly phoneVisibleToWorkspaceMembers: boolean;
  /** Label colours are shown with a small shape beside each (colour-blind mode). */
  readonly colourBlindLabels: boolean;
  readonly version: number;
}

/** What a preferences save may change; every field is optional. */
export type AccountPreferencesPatch = Partial<
  Omit<AccountPreferences, "version">
>;

/** The member's job title in one workspace (`Workspaces.Members.*JobTitle`). */
export interface MyMemberProfile {
  /** `""` when none. */
  readonly jobTitle: string;
  readonly version: number;
  /** ISO timestamp the person joined the workspace. */
  readonly joinedAt: string | null;
}

export interface AccountSecuritySummary {
  readonly serverTime: string;
  readonly hasPassword: boolean;
  readonly passwordChangedAt: string | null;
  readonly twoFactorEnabled: boolean;
  readonly recoveryCodesLeft: number;
  readonly activeSessionCount: number;
  /** Sign-in providers linked to the account ("google", "github"). */
  readonly linkedProviders: readonly string[];
}

export type AccountDeviceKind = "desktop" | "phone" | "tablet";

/** One sign-in of the person; the producer has no place and no last-active time. */
export interface AccountSession {
  readonly id: string;
  readonly status: "active" | "revoked" | "expired";
  readonly createdAt: string;
  readonly expiresAt: string;
  readonly isCurrent: boolean;
  /** "Chrome on macOS", read from the user agent. */
  readonly device: string;
  readonly kind: AccountDeviceKind;
  readonly ipAddress: string | null;
}

export type AccountActivityType =
  | "SignInSucceeded"
  | "SignInFailed"
  | "PasswordChanged"
  | "PasswordReset"
  | "MfaEnabled"
  | "MfaDisabled"
  | "SessionRevoked"
  | "OtherSessionsRevoked"
  | "ProviderLinked"
  | "ProviderUnlinked";

export interface AccountActivityEntry {
  readonly id: string;
  readonly type: AccountActivityType | string;
  readonly occurredAt: string;
  readonly ipAddress: string | null;
  readonly device: string;
}

export interface AccountActivityPage {
  readonly items: readonly AccountActivityEntry[];
  /** Pass back as `cursor` for the next page; `null` = the end. */
  readonly nextCursor: string | null;
}

/** The authenticator the person adds in step one of turning two-factor on. */
export interface TwoFactorEnrollment {
  readonly methodId: string;
  readonly secret: string;
  readonly otpAuthUri: string;
}

/** What turning two-factor on gave back: the codes (shown once) and how many other devices it signed out. */
export interface TwoFactorActivation {
  readonly recoveryCodes: readonly string[];
  readonly otherSessionsEnded: number;
}

/** What proves the person is present before a sensitive change. */
export type StepUpFactor = "mfa" | "password" | "oauth";

export type StepUpPurpose =
  | "DisableMfa"
  | "RegenerateRecoveryCodes"
  | "ChangePassword"
  | "RevokeOtherSessions"
  | "EnrollMfa"
  | "LinkOAuth"
  | "UnlinkOAuth"
  | "ChangeSecurityIdentity"
  | "IssueApiToken"
  | "TransferWorkspaceOwnership"
  | "ManageAccountLifecycle";

/** What a handover proof is for: the workspace and the person who becomes Owner. The producer refuses the proof for any other. */
export interface StepUpTarget {
  readonly workspaceId: string;
  readonly newOwnerId: string;
}

/** What a token may do: read or write one context (`work`, `docs`, `chat`), or read the workspace itself. Write does not imply read. */
export const ACCOUNT_TOKEN_SCOPES = [
  "work:read",
  "work:write",
  "docs:read",
  "docs:write",
  "chat:read",
  "chat:write",
  "workspace:read",
] as const;
export type AccountTokenScope = (typeof ACCOUNT_TOKEN_SCOPES)[number];

/** One API token of a workspace; never the secret, only the last characters. */
export interface AccountApiToken {
  readonly id: string;
  readonly name: string;
  readonly status: "active" | "revoked" | "expired";
  readonly lastUsedAt: string | null;
  readonly expiresAt: string | null;
  readonly createdAt: string;
  /** `null` for a token issued before the suffix was kept. */
  readonly suffix: string | null;
  /** Fixed at issue. Empty only for a token that carries none, which reaches nothing. */
  readonly scopes: readonly AccountTokenScope[];
  /** Why a revoked token stopped; `null` while it is active or when it was revoked before the reason was kept. */
  readonly revokedReason?: AccountApiTokenRevokedReason | null;
}

/** Revoked by a person from this page, or because its issuer was removed, suspended or left the workspace. */
export type AccountApiTokenRevokedReason =
  "manual" | "member-removed" | "member-suspended" | "member-left";

export interface AccountApiTokenPage {
  readonly items: readonly AccountApiToken[];
  readonly nextCursor: string | null;
}

export interface StepUpRequirement {
  readonly factor: StepUpFactor;
  /** The challenge a second-factor answer quotes. */
  readonly challengeToken: string | null;
}

export type AccountWorkspaceRole = "owner" | "admin" | "member" | "guest";

/**
 * One workspace of the signed-in person (`Workspaces.Members.ListMyWorkspaces`).
 * A count is `null` when the person may not see it (a guest sees no people
 * count, only an owner or admin sees the department count).
 */
export interface AccountWorkspaceEntry {
  readonly id: string;
  readonly name: string;
  readonly role: AccountWorkspaceRole;
  readonly memberCount: number | null;
  readonly departmentCount: number | null;
  readonly isDefault: boolean;
  /** `false` for the last owner, who has to hand the ownership over first. */
  readonly canLeave: boolean;
  /** Read-only for every member; listed only to its owners and admins, who open it from here. */
  readonly isArchived: boolean;
}

/**
 * One workspace of the Owner's "Recently deleted" list (owner decision 2026-11-01): restorable until
 * `purgeAfter`, then the producer erases it. `version` is what the restore write quotes.
 */
export interface DeletedWorkspaceEntry {
  readonly id: string;
  readonly name: string;
  readonly deletedAt: string;
  readonly purgeAfter: string;
  readonly version: number;
}

/** Why a profile photo was not changed. */
export type AccountPhotoFailure = "unsupported" | "too-large" | "failed";

/** Why leaving a workspace did not happen. */
export type AccountLeaveFailure = "last-owner" | "failed";

/** The Account roles (`AccountRole`); `null` reaches the Account only through a workspace. */
export type AccountRoleName =
  "Owner" | "Admin" | "Member" | "BillingAdmin" | "SecurityAdmin";

/** One change to the Account's custom roles (`Governance.Roles.Activity`). */
export interface AccountRoleActivity {
  readonly id: string;
  readonly kind: "Created" | "Updated" | "Archived" | "Assigned" | "Removed";
  readonly actorName: string | null;
  readonly roleName: string;
  readonly workspaceId: string | null;
  readonly subjectName: string | null;
  readonly occurredAt: string;
}

/** `plan` is null for anyone but the Owner, and when it cannot be read. */
export interface AccountAdminOverview {
  readonly account: {
    readonly id: string;
    readonly name: string;
    readonly myRole: AccountRoleName | null;
    readonly people: number;
  };
  readonly workspaces: readonly {
    readonly id: string;
    readonly name: string;
    readonly memberCount: number | null;
  }[];
  readonly roles: {
    readonly builtIn: number;
    readonly customActive: number;
    readonly archived: number;
  };
  readonly plan: {
    readonly name: string;
    readonly customRoles: boolean;
  } | null;
  readonly activity: readonly AccountRoleActivity[];
}

/** The kinds of `account.account_admin_changes` (`Accounts.Audit.List`). */
export type AccountAdminChangeKind =
  | "AccountRenamed"
  | "AccountLegalNameChanged"
  | "MfaRequirementChanged"
  | "SsoRequirementChanged"
  | "SsoProviderSaved"
  | "SsoProviderRemoved"
  | "SsoDomainAdded"
  | "SsoDomainVerified"
  | "SsoDomainRemoved"
  | "DirectoryTokenIssued"
  | "DirectoryTokenRevoked"
  | "DirectorySettingsChanged"
  | "DirectoryMemberProvisioned"
  | "DirectoryMemberDeprovisioned"
  | "DirectoryWorkspaceProvisioned"
  | "BillingCustomerCreated"
  | "BillingSubscriptionChanged"
  | "BillingInvoiceChanged"
  | "BillingInvoicePaymentRequested"
  | "BillingInvoiceDocumentRequested"
  | "BillingCancellationRequested"
  | "BillingResumeRequested"
  | "BillingDowngradeRequested"
  | "BillingDowngradeCancelRequested"
  | "BillingPaymentMethodChanged"
  | "BillingCheckoutRequested"
  | "BillingPortalRequested"
  | "BillingSalesRequested"
  | "BillingInvoiceProfileChanged";

export type AccountAuditArea =
  "all" | "account" | "security" | "roles" | "billing";

export type AccountAuditWindow = "7d" | "30d" | "90d" | "all";

/** `summary` is "On" or "Off" for a requirement switch, a name or a domain otherwise. */
export interface AccountAdminChange {
  readonly source: "account";
  readonly id: string;
  readonly kind: AccountAdminChangeKind;
  readonly actorName: string | null;
  /** Who acted when no person of the account did. */
  readonly actorSource?: "PaymentProvider" | "Operator" | null;
  readonly summary: string;
  readonly occurredAt: string;
}

export type AccountAuditEntry =
  AccountAdminChange | ({ readonly source: "role" } & AccountRoleActivity);

/** `null` once that trail has nothing older; `before: null` starts it from the newest. */
export interface AccountAuditCursor {
  readonly account: { readonly before: string | null } | null;
  readonly role: { readonly before: string | null } | null;
}

export interface AccountAuditPage {
  readonly entries: readonly AccountAuditEntry[];
  readonly next: AccountAuditCursor | null;
}

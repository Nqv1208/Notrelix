import { resolveApiAssetUrl } from "@notrelix/contracts";
import { getActiveAccountId } from "@notrelix/kernel";
import {
  parseSsoDomain,
  parseSsoProviderSaved,
  parseSsoSettings,
  type SsoDomain,
  type SsoProviderInput,
  type SsoProviderSaved,
  type SsoSettings,
} from "../sso";
import {
  parseScimSettings,
  parseScimToken,
  type ScimSettings,
  type ScimToken,
  type ScimWorkspaceRole,
} from "../scim";
import {
  parseAccountInfo,
  parseInvitation,
  parseInviteResult,
  parseLifecycle,
  parseMemberPage,
  parseRegion,
  parseRoute,
  parseRoutes,
  type AccountInfo,
  type AccountInvitation,
  type AccountLifecycle,
  type AccountMemberPage,
  type AccountMemberQuery,
  type AccountRegion,
  type AccountRoutes,
  type InviteInput,
  type InviteResult,
  type MemberAction,
  type RouteChange,
  type WorkspaceRoute,
} from "../administration";
import {
  parseMyAccountPage,
  type AccountPlanLabel,
  type CreateAccountInput,
  type MyAccount,
  type MyAccountPage,
} from "../my-accounts";
import {
  parseCustomRoles,
  parsePermissionCatalog,
  type CustomRole,
  type PermissionCatalogAction,
  parseRoleUsage,
  type ArchiveDestination,
  type RoleDraft,
  type RoleUsage,
} from "../roles";
import type {
  AccountApiTokenRevokedReason,
  AccountLeaveFailure,
  AccountPhotoFailure,
  AccountWorkspaceEntry,
  DeletedWorkspaceEntry,
  AccountWorkspaceRole,
  AccountActivityEntry,
  AccountActivityPage,
  AccountDeviceKind,
  AccountPreferences,
  AccountPreferencesPatch,
  AccountSecuritySummary,
  AccountSession,
  AccountTheme,
  MyMemberProfile,
  StepUpFactor,
  StepUpPurpose,
  StepUpRequirement,
  StepUpTarget,
  TwoFactorActivation,
  TwoFactorEnrollment,
  UserProfile,
  AccountApiTokenPage,
  AccountTokenScope,
  AccountAdminChangeKind,
  AccountAdminOverview,
  AccountAuditArea,
  AccountAuditCursor,
  AccountAuditEntry,
  AccountAuditPage,
  AccountRoleActivity,
  AccountRoleName,
} from "../types/account";
import { ACCOUNT_TOKEN_SCOPES } from "../types/account";

export interface AccountApiClient {
  get<T>(
    url: string,
    options?: {
      skipGlobalErrorToast?: boolean;
      headers?: Record<string, string>;
    },
  ): Promise<T>;
  post<T>(
    url: string,
    body?: unknown,
    options?: {
      skipGlobalErrorToast?: boolean;
      skipAuthRefresh?: boolean;
      headers?: Record<string, string>;
      idempotencyKey?: string;
    },
  ): Promise<T>;
  put<T>(
    url: string,
    body?: unknown,
    options?: {
      skipGlobalErrorToast?: boolean;
      headers?: Record<string, string>;
    },
  ): Promise<T>;
  patch<T>(
    url: string,
    body: unknown,
    options?: {
      skipGlobalErrorToast?: boolean;
      headers?: Record<string, string>;
      idempotencyKey?: string;
    },
  ): Promise<T>;
  delete<T>(
    url: string,
    options?: {
      skipGlobalErrorToast?: boolean;
      headers?: Record<string, string>;
    },
  ): Promise<T>;
  /** Multipart upload; `PUT` replaces a resource. */
  upload<T>(
    url: string,
    form: FormData,
    options: { method?: "POST" | "PUT"; idempotencyKey?: string },
  ): Promise<T>;
}

export interface AccountEndpoints {
  auth: {
    /** Names the member's own Account (`accountId`); the client's cache scope id is not it. */
    bootstrap: string;
    profile: string;
    securitySummary: string;
    securityActivity: string;
    stepUpRequirement: string;
    stepUpCompleteMfa: string;
    stepUpCompletePassword: string;
    stepUpClaimProvider: string;
    oauthStepUpStart: (provider: string) => string;
    oauthLinkStart: (provider: string) => string;
    oauthUnlink: (provider: string) => string;
    sessions: string;
    sessionRevoke: (sessionId: string) => string;
    sessionsRevokeOthers: string;
    mfaEnrollmentStart: string;
    mfaEnrollmentVerify: string;
    mfaDisable: string;
    mfaRecoveryCodes: string;
    changePassword: string;
    setPassword: string;
  };
  users: {
    updateProfile: string;
    email: string;
    preferences: string;
    avatar: string;
  };
  account: {
    workspaces: string;
    defaultWorkspace: string;
    leaveWorkspace: (workspaceId: string) => string;
  };
  /** `Workspaces.Workspaces.GetDeletedWorkspaces`: the Owner's Recently deleted list. */
  accounts: {
    deletedWorkspaces: (accountId: string) => string;
    workspaces: (accountId: string) => string;
    list: string;
    planLabel: (accountId: string) => string;
    current: string;
    roles: string;
    role: (roleId: string) => string;
    roleArchive: (roleId: string) => string;
    roleUsage: (roleId: string) => string;
    roleActivity: string;
    permissionCatalog: string;
    audit: string;
    securityPolicy: string;
    mfaPolicy: string;
    sso: string;
    ssoProvider: string;
    ssoDomains: string;
    ssoDomain: (domainId: string) => string;
    ssoDomainVerify: (domainId: string) => string;
    ssoRequire: string;
    scim: string;
    scimToken: string;
    scimWorkspaces: string;
    ssoDomainAutoJoin: (domainId: string) => string;
    rename: string;
    legalName: string;
    members: string;
    memberRole: (memberId: string) => string;
    memberStatus: (memberId: string) => string;
    memberTransfer: (memberId: string) => string;
    invitations: string;
    invitationRevoke: (invitationId: string) => string;
    invitationAccept: string;
    lifecycle: string;
    lifecycleClose: string;
    lifecycleReopen: string;
    region: string;
    routes: string;
    routeChange: (routeId: string) => string;
  };
  workspaces: {
    apiTokens: (workspaceId: string) => string;
    apiToken: (workspaceId: string, tokenId: string) => string;
    detail: (workspaceId: string) => string;
    unarchive: (workspaceId: string) => string;
    restore: (workspaceId: string) => string;
    myJobTitle: (workspaceId: string) => string;
    myMembership: (workspaceId: string) => string;
    billingPlan: (workspaceId: string) => string;
  };
}

const ACCOUNT_ROLE_NAMES: readonly AccountRoleName[] = [
  "Owner",
  "Admin",
  "Member",
  "BillingAdmin",
  "SecurityAdmin",
];
const ROLE_ACTIVITY_KINDS: readonly AccountRoleActivity["kind"][] = [
  "Created",
  "Updated",
  "Archived",
  "Assigned",
  "Removed",
];
const SECURITY_CHANGES: readonly AccountAdminChangeKind[] = [
  "MfaRequirementChanged",
  "SsoRequirementChanged",
  "SsoProviderSaved",
  "SsoProviderRemoved",
  "SsoDomainAdded",
  "SsoDomainVerified",
  "SsoDomainRemoved",
  "DirectoryTokenIssued",
  "DirectoryTokenRevoked",
  "DirectorySettingsChanged",
  "DirectoryMemberProvisioned",
  "DirectoryMemberDeprovisioned",
  "DirectoryWorkspaceProvisioned",
];
/** Served only to a reader who may see billing. */
const BILLING_CHANGES: readonly AccountAdminChangeKind[] = [
  "BillingCustomerCreated",
  "BillingSubscriptionChanged",
  "BillingInvoiceChanged",
  "BillingInvoicePaymentRequested",
  "BillingInvoiceDocumentRequested",
  "BillingCancellationRequested",
  "BillingResumeRequested",
  "BillingDowngradeRequested",
  "BillingDowngradeCancelRequested",
  "BillingPaymentMethodChanged",
  "BillingCheckoutRequested",
  "BillingPortalRequested",
  "BillingSalesRequested",
  "BillingInvoiceProfileChanged",
];
const ACCOUNT_CHANGES: readonly AccountAdminChangeKind[] = [
  "AccountRenamed",
  "AccountLegalNameChanged",
  ...SECURITY_CHANGES,
  ...BILLING_CHANGES,
];
/** Which kinds of the Account trail an area asks for; `null` skips that trail. */
const AREA_KINDS: Record<
  AccountAuditArea,
  readonly AccountAdminChangeKind[] | null
> = {
  all: [],
  account: ["AccountRenamed", "AccountLegalNameChanged"],
  security: SECURITY_CHANGES,
  roles: null,
  billing: BILLING_CHANGES,
};
const AUDIT_PAGE = 20;

interface RoleActivityRow {
  id?: string;
  kind?: string;
  actorName?: string | null;
  roleName?: string;
  workspaceId?: string | null;
  subjectName?: string | null;
  occurredAt?: string;
}

function roleActivityOf(rows: readonly RoleActivityRow[] | undefined) {
  return (rows ?? []).flatMap((a): AccountRoleActivity[] => {
    const kind = ROLE_ACTIVITY_KINDS.find((k) => k === a.kind);
    return kind && a.id && a.occurredAt
      ? [
          {
            id: a.id,
            kind,
            actorName: a.actorName ?? null,
            roleName: a.roleName ?? "",
            workspaceId: a.workspaceId ?? null,
            subjectName: a.subjectName ?? null,
            occurredAt: a.occurredAt,
          },
        ]
      : [];
  });
}

function query(params: Record<string, string | readonly string[] | null>) {
  const search = new URLSearchParams();
  for (const [key, value] of Object.entries(params)) {
    if (value === null) continue;
    for (const one of typeof value === "string" ? [value] : value)
      search.append(key, one);
  }
  return search.toString();
}

/**
 * The page shows the newest `limit` of both trails together. A trail continues from its last row
 * on this page; one with fetched rows left over is read again from there, so nothing is skipped.
 */
export function mergeAuditPage(
  cursor: AccountAuditCursor,
  account: { items: readonly AccountAuditEntry[]; hasMore: boolean } | null,
  role: { items: readonly AccountAuditEntry[]; hasMore: boolean } | null,
  limit: number,
): AccountAuditPage {
  const entries = [...(account?.items ?? []), ...(role?.items ?? [])]
    .sort((a, b) => Date.parse(b.occurredAt) - Date.parse(a.occurredAt))
    .slice(0, limit);
  const nextOf = (
    from: AccountAuditCursor["account"],
    read: { items: readonly AccountAuditEntry[]; hasMore: boolean } | null,
  ): AccountAuditCursor["account"] => {
    if (!from || !read) return null;
    const shown = read.items.filter((item) => entries.includes(item));
    const last = shown[shown.length - 1];
    if (shown.length < read.items.length)
      return { before: last?.occurredAt ?? from.before };
    return read.hasMore && last ? { before: last.occurredAt } : null;
  };
  const next = {
    account: nextOf(cursor.account, account),
    role: nextOf(cursor.role, role),
  };
  return {
    entries,
    next: next.account || next.role ? next : null,
  };
}

/** The workspace roles every Account has: Owner, Admin, Member, Guest. */
const BUILT_IN_ROLES = 4;
/** The overview lists this many recent changes; the trail has the rest. */
const ACTIVITY_SHOWN = 4;

/** Quiet: the account pages say what went wrong themselves, and a refused step-up is not a lost session. */
/** Quiet but session-refreshing: the pages report a refused call themselves. */
const PAGE_QUIET = { skipGlobalErrorToast: true } as const;

const QUIET = { skipGlobalErrorToast: true, skipAuthRefresh: true } as const;

// ─── The one mapping owner: backend shapes into the pages' models ──────────

interface UserWire {
  readonly id?: string;
  readonly email?: string | null;
  readonly name?: string | null;
  readonly avatarUrl?: string | null;
}

export function toUserProfile(wire: UserWire): UserProfile {
  return {
    id: wire.id ?? "",
    email: wire.email ?? "",
    name: wire.name ?? "",
    avatarUrl: resolveApiAssetUrl(wire.avatarUrl),
  };
}

interface WorkspaceEntryWire {
  readonly id?: string;
  readonly name?: string | null;
  readonly role?: string | null;
  readonly memberCount?: number | null;
  readonly departmentCount?: number | null;
  readonly isDefault?: boolean;
  readonly canLeave?: boolean;
  readonly isArchived?: boolean;
}

const WORKSPACE_ROLES: readonly AccountWorkspaceRole[] = [
  "owner",
  "admin",
  "member",
  "guest",
];

/** The one place the producer's capitalised role and nullable counts become the page's model. */
export function toWorkspaceEntry(
  wire: WorkspaceEntryWire,
): AccountWorkspaceEntry {
  const role = (wire.role ?? "").toLowerCase();
  return {
    id: wire.id ?? "",
    name: wire.name ?? "",
    role: WORKSPACE_ROLES.find((known) => known === role) ?? "member",
    memberCount: wire.memberCount ?? null,
    departmentCount: wire.departmentCount ?? null,
    isDefault: wire.isDefault ?? false,
    canLeave: wire.canLeave ?? false,
    isArchived: wire.isArchived ?? false,
  };
}

/** The error code of a refused call (`errorCode` of the problem answer), when there is one. */
function errorCodeOf(error: unknown): string | null {
  const code = (error as { code?: unknown } | null)?.code;
  return typeof code === "string" ? code : null;
}

/** A photo the page refuses before sending: what the producer accepts, with a safety margin on the size. */
export const AVATAR_MAX_BYTES = 1_500_000;
const AVATAR_TYPES = ["image/png", "image/jpeg", "image/webp"];

export function checkAvatarFile(file: {
  readonly type: string;
  readonly size: number;
}): Extract<AccountPhotoFailure, "unsupported" | "too-large"> | null {
  if (!AVATAR_TYPES.includes(file.type)) return "unsupported";
  if (file.size > AVATAR_MAX_BYTES) return "too-large";
  return null;
}

export function photoFailureOf(error: unknown): AccountPhotoFailure {
  const code = errorCodeOf(error);
  if (code === "identity.avatar.too-large") return "too-large";
  if (code === "identity.avatar.unsupported-format") return "unsupported";
  return "failed";
}

export function leaveFailureOf(error: unknown): AccountLeaveFailure {
  return errorCodeOf(error) === "workspaces.member.last-owner-cannot-leave"
    ? "last-owner"
    : "failed";
}

interface PreferencesWire {
  readonly locale?: string | null;
  readonly timezone?: string | null;
  readonly theme?: string | null;
  readonly phone?: string | null;
  readonly phoneVisibleToWorkspaceMembers?: boolean;
  readonly colourBlindLabels?: boolean;
  readonly version?: number;
}

const THEMES: readonly AccountTheme[] = ["light", "dark", "system"];

export function toPreferences(wire: PreferencesWire): AccountPreferences {
  const theme = THEMES.find((candidate) => candidate === wire.theme);
  return {
    locale: wire.locale ?? "vi",
    timezone: wire.timezone ?? "UTC",
    theme: theme ?? "system",
    phone: wire.phone ?? "",
    phoneVisibleToWorkspaceMembers:
      wire.phoneVisibleToWorkspaceMembers ?? false,
    colourBlindLabels: wire.colourBlindLabels ?? false,
    version: wire.version ?? 0,
  };
}

interface SummaryWire {
  readonly serverTime?: string;
  readonly hasPasswordCredential?: boolean;
  readonly passwordChangedAt?: string | null;
  readonly mfa?: {
    readonly isEnabled?: boolean;
    readonly recoveryCodesRemaining?: number;
  } | null;
  readonly activeSessionCount?: number;
  readonly linkedProviders?: readonly string[] | null;
}

export function toSecuritySummary(wire: SummaryWire): AccountSecuritySummary {
  return {
    serverTime: wire.serverTime ?? new Date().toISOString(),
    hasPassword: wire.hasPasswordCredential ?? false,
    passwordChangedAt: wire.passwordChangedAt ?? null,
    twoFactorEnabled: wire.mfa?.isEnabled ?? false,
    recoveryCodesLeft: wire.mfa?.recoveryCodesRemaining ?? 0,
    activeSessionCount: wire.activeSessionCount ?? 0,
    linkedProviders: wire.linkedProviders ?? [],
  };
}

/** The label and kind of a device from its user agent: the producer sends no device name. */
export function describeDevice(userAgent: string | null | undefined): {
  device: string;
  kind: AccountDeviceKind;
} {
  const ua = userAgent ?? "";
  const kind: AccountDeviceKind = /iPad|Tablet/i.test(ua)
    ? "tablet"
    : /iPhone|Mobile/i.test(ua)
      ? "phone"
      : "desktop";
  const browser = /Edg\//.test(ua)
    ? "Edge"
    : /Firefox\//.test(ua)
      ? "Firefox"
      : /Chrome\//.test(ua)
        ? "Chrome"
        : /Safari\//.test(ua)
          ? "Safari"
          : null;
  const system = /Windows/.test(ua)
    ? "Windows"
    : /iPad/.test(ua)
      ? "iPad"
      : /iPhone|iOS/.test(ua)
        ? "iPhone"
        : /Mac OS X|Macintosh/.test(ua)
          ? "macOS"
          : /Android/.test(ua)
            ? "Android"
            : /Linux/.test(ua)
              ? "Linux"
              : null;
  const device =
    browser && system ? `${browser} · ${system}` : (browser ?? system ?? "");
  return { device, kind };
}

interface SessionWire {
  readonly id?: string;
  readonly status?: number | string;
  readonly createdAt?: string;
  readonly expiresAt?: string;
  readonly ipAddress?: string | null;
  readonly userAgent?: string | null;
  readonly isCurrent?: boolean;
}

/** `SessionStatus` is the enum value (0 active, 1 revoked, 2 expired) or its name. */
function sessionStatus(value: SessionWire["status"]): AccountSession["status"] {
  if (value === 1 || value === "Revoked") return "revoked";
  if (value === 2 || value === "Expired") return "expired";
  return "active";
}

export function toSession(wire: SessionWire): AccountSession {
  return {
    id: wire.id ?? "",
    status: sessionStatus(wire.status),
    createdAt: wire.createdAt ?? "",
    expiresAt: wire.expiresAt ?? "",
    isCurrent: wire.isCurrent ?? false,
    ipAddress: wire.ipAddress ?? null,
    ...describeDevice(wire.userAgent),
  };
}

interface ActivityPageWire {
  readonly items?:
    | readonly {
        readonly id?: string;
        readonly type?: string;
        readonly occurredAt?: string;
        readonly ipAddress?: string | null;
        readonly userAgent?: string | null;
      }[]
    | null;
  readonly nextCursor?: string | null;
}

export function toActivityPage(wire: ActivityPageWire): AccountActivityPage {
  const items: AccountActivityEntry[] = (wire.items ?? []).map((item) => ({
    id: item.id ?? "",
    type: item.type ?? "",
    occurredAt: item.occurredAt ?? "",
    ipAddress: item.ipAddress ?? null,
    device: describeDevice(item.userAgent).device,
  }));
  return { items, nextCursor: wire.nextCursor ?? null };
}

interface ApiTokenPageWire {
  readonly items?:
    | readonly {
        readonly id?: string;
        readonly name?: string;
        readonly status?: string;
        readonly lastUsedAt?: string | null;
        readonly expiresAt?: string | null;
        readonly createdAt?: string;
        readonly suffix?: string | null;
        readonly scopes?: readonly string[] | null;
        readonly revokedReason?: string | null;
      }[]
    | null;
  readonly nextCursor?: string | null;
}

/** The producer names the reason (`ApiTokenRevokedReason`, serialized as a string). */
const REVOKED_REASONS: Readonly<Record<string, AccountApiTokenRevokedReason>> =
  {
    Manual: "manual",
    MemberRemoved: "member-removed",
    MemberSuspended: "member-suspended",
    MemberLeft: "member-left",
  };

export function toApiTokenPage(wire: ApiTokenPageWire): AccountApiTokenPage {
  return {
    items: (wire.items ?? []).map((item) => ({
      id: item.id ?? "",
      name: item.name ?? "",
      status:
        item.status === "Revoked" || item.status === "Expired"
          ? (item.status.toLowerCase() as "revoked" | "expired")
          : "active",
      lastUsedAt: item.lastUsedAt ?? null,
      expiresAt: item.expiresAt ?? null,
      createdAt: item.createdAt ?? "",
      suffix: item.suffix ?? null,
      scopes: ACCOUNT_TOKEN_SCOPES.filter((scope) =>
        (item.scopes ?? []).includes(scope),
      ),
      revokedReason: REVOKED_REASONS[item.revokedReason ?? ""] ?? null,
    })),
    nextCursor: wire.nextCursor ?? null,
  };
}

/** The producer names the factor (`StepUpRequiredFactor`, serialized as a string). */
const FACTORS: Readonly<Record<string, StepUpFactor>> = {
  MfaChallenge: "mfa",
  Password: "password",
  OAuth: "oauth",
};

export function toStepUpRequirement(wire: {
  readonly requiredFactor?: string;
  readonly challengeToken?: string | null;
}): StepUpRequirement {
  return {
    factor: FACTORS[wire.requiredFactor ?? ""] ?? "password",
    challengeToken: wire.challengeToken ?? null,
  };
}

export function createAccountService(
  api: AccountApiClient,
  endpoints: AccountEndpoints,
) {
  /** The Account the person acts in: the one the host made active, else the member's own named by the bootstrap. */
  const activeAccount = async (): Promise<string | null> => {
    const active = getActiveAccountId();
    if (active) return active;
    const bootstrap = await api.get<{ accountId?: string | null }>(
      endpoints.auth.bootstrap,
      PAGE_QUIET,
    );
    return bootstrap?.accountId ?? null;
  };
  /** Account-scoped routes name the Account in `X-Account-Id`. */
  const accountHeader = async (): Promise<Record<string, string>> => {
    const id = await activeAccount();
    return id ? { "X-Account-Id": id } : {};
  };
  const currentAccount = async (): Promise<AccountAdminOverview["account"]> => {
    const account = await api.get<{
      id?: string;
      name?: string;
      myRole?: string | null;
      people?: number;
    }>(endpoints.accounts.current, {
      ...PAGE_QUIET,
      headers: await accountHeader(),
    });
    return {
      id: account?.id ?? "",
      name: account?.name ?? "",
      myRole: ACCOUNT_ROLE_NAMES.find((r) => r === account?.myRole) ?? null,
      people: account?.people ?? 0,
    };
  };
  return {
    /**
     * Whether the person may act in the Account: it answers the Account read for it. A refusal
     * (403, or 404 for an Account that is gone) means they are not an active member; any other
     * failure is "unknown" and is thrown.
     */
    async isMemberOf(accountId: string): Promise<boolean> {
      try {
        await api.get(endpoints.accounts.current, {
          ...PAGE_QUIET,
          headers: { "X-Account-Id": accountId },
        });
        return true;
      } catch (failure) {
        const status = (failure as { status?: number } | null)?.status;
        if (status === 403 || status === 404) return false;
        throw failure;
      }
    },

    async getProfile(): Promise<UserProfile> {
      return toUserProfile(await api.get<UserWire>(endpoints.auth.profile));
    },

    async updateProfile(profile: { name?: string }): Promise<void> {
      await api.patch<unknown>(endpoints.users.updateProfile, profile);
    },

    async getPreferences(): Promise<AccountPreferences> {
      return toPreferences(
        await api.get<PreferencesWire>(endpoints.users.preferences),
      );
    },

    /** The save quotes the version it was read at; a stale one answers 412. */
    async updatePreferences(
      patch: AccountPreferencesPatch,
      expectedVersion: number,
    ): Promise<AccountPreferences> {
      return toPreferences(
        await api.patch<PreferencesWire>(endpoints.users.preferences, {
          ...patch,
          expectedVersion,
        }),
      );
    },

    /** The signed-in member's own row: job title, its version and when they joined. */
    /** Only the person's own active memberships, ordered by name. */
    async listMyWorkspaces(): Promise<AccountWorkspaceEntry[]> {
      const wire = await api.get<WorkspaceEntryWire[]>(
        endpoints.account.workspaces,
        PAGE_QUIET,
      );
      return wire.map(toWorkspaceEntry);
    },

    /** Answers 204; a workspace the person does not belong to answers 404. */
    async setDefaultWorkspace(workspaceId: string): Promise<void> {
      await api.put<void>(
        endpoints.account.defaultWorkspace,
        { workspaceId },
        PAGE_QUIET,
      );
    },

    /**
     * Answers 204; the last owner is refused with `workspaces.member.last-owner-cannot-leave`. Leaving
     * is not idempotent on the producer (a second attempt answers 404), so a 404 means the person is
     * already out, which is what they asked for: it is done, not a failure.
     */
    async leaveWorkspace(workspaceId: string): Promise<void> {
      try {
        await api.delete<void>(
          endpoints.account.leaveWorkspace(workspaceId),
          PAGE_QUIET,
        );
      } catch (error) {
        const { kind, status } = (error ?? {}) as {
          kind?: unknown;
          status?: unknown;
        };
        if (status !== 404 && kind !== "not_found") throw error;
      }
    },

    /**
     * Brings an archived workspace back (Owner or Admin). The write quotes the workspace version read
     * just before it; a version that is not a positive number sends nothing. Answers 204; a version
     * that moved meanwhile answers 412 and the list is read again.
     */
    async unarchiveWorkspace(workspaceId: string): Promise<void> {
      const workspace = await api.get<{ version?: unknown }>(
        endpoints.workspaces.detail(workspaceId),
        PAGE_QUIET,
      );
      const expectedVersion = workspace?.version;
      if (typeof expectedVersion !== "number" || expectedVersion <= 0)
        throw new Error("The workspace version is not known");
      await api.post<void>(
        endpoints.workspaces.unarchive(workspaceId),
        { expectedVersion },
        PAGE_QUIET,
      );
    },

    /**
     * The workspaces of the Account that the person owns and deleted inside the last 30 days, newest first.
     * Anyone who owns none gets an empty list. The producer owns every fact; nothing is derived here.
     */
    async listDeletedWorkspaces(): Promise<DeletedWorkspaceEntry[]> {
      // The list lives under the Account the person acts in.
      const accountId = await activeAccount();
      if (!accountId) return [];
      const wire = await api.get<readonly Partial<DeletedWorkspaceEntry>[]>(
        endpoints.accounts.deletedWorkspaces(accountId),
        PAGE_QUIET,
      );
      return (Array.isArray(wire) ? wire : []).flatMap((row) =>
        typeof row.id === "string" &&
        typeof row.name === "string" &&
        typeof row.deletedAt === "string" &&
        typeof row.purgeAfter === "string" &&
        typeof row.version === "number" &&
        row.version > 0
          ? [
              {
                id: row.id,
                name: row.name,
                deletedAt: row.deletedAt,
                purgeAfter: row.purgeAfter,
                version: row.version,
              },
            ]
          : [],
      );
    },

    /**
     * Restores a deleted workspace (Owner only, inside the window): everything comes back as it was.
     * The write quotes the version the list carried; a version that moved answers 412 and an expired
     * window or a workspace the person does not own answers a refusal, and the list is read again.
     */
    async restoreWorkspace(
      workspaceId: string,
      expectedVersion: number,
    ): Promise<void> {
      await api.post<void>(
        endpoints.workspaces.restore(workspaceId),
        { expectedVersion },
        PAGE_QUIET,
      );
    },

    /** Sends the file itself (multipart part `file`); answers the new photo address. */
    async uploadAvatar(file: File): Promise<string | null> {
      const form = new FormData();
      form.append("file", file, file.name);
      const wire = await api.upload<{ avatarUrl?: string | null }>(
        endpoints.users.avatar,
        form,
        { method: "PUT" },
      );
      return resolveApiAssetUrl(wire.avatarUrl);
    },

    async removeAvatar(): Promise<void> {
      await api.delete<unknown>(endpoints.users.avatar, PAGE_QUIET);
    },

    async getMyMemberProfile(workspaceId: string): Promise<MyMemberProfile> {
      const wire = await api.get<{
        jobTitle?: string | null;
        version?: number;
        joinedAt?: string | null;
      }>(endpoints.workspaces.myMembership(workspaceId));
      return {
        jobTitle: wire.jobTitle ?? "",
        version: wire.version ?? 0,
        joinedAt: wire.joinedAt ?? null,
      };
    },

    async updateMyJobTitle(
      workspaceId: string,
      jobTitle: string,
      expectedVersion: number,
    ): Promise<void> {
      await api.put<unknown>(endpoints.workspaces.myJobTitle(workspaceId), {
        jobTitle,
        expectedVersion,
      });
    },

    /** Metadata only, newest first; `cursor` is the previous page's `nextCursor`. */
    async listApiTokens(
      workspaceId: string,
      cursor?: string | null,
    ): Promise<AccountApiTokenPage> {
      const query = cursor ? `?cursor=${encodeURIComponent(cursor)}` : "";
      return toApiTokenPage(
        await api.get<ApiTokenPageWire>(
          `${endpoints.workspaces.apiTokens(workspaceId)}${query}`,
          QUIET,
        ),
      );
    },

    /** Spends an `IssueApiToken` proof. The secret is in this answer alone: hold it in memory, never store it. */
    async issueApiToken(
      workspaceId: string,
      input: {
        name: string;
        expiresAt: string;
        scopes: readonly AccountTokenScope[];
        stepUpToken: string;
      },
    ): Promise<{ id: string; secret: string; name: string }> {
      const wire = await api.post<{
        id?: string;
        rawSecret?: string;
        name?: string;
      }>(endpoints.workspaces.apiTokens(workspaceId), input, QUIET);
      return {
        id: wire.id ?? "",
        secret: wire.rawSecret ?? "",
        name: wire.name ?? input.name,
      };
    },

    /** Takes effect at once; revoking a revoked token is a success. */
    async revokeApiToken(workspaceId: string, tokenId: string): Promise<void> {
      await api.delete<void>(
        endpoints.workspaces.apiToken(workspaceId, tokenId),
        QUIET,
      );
    },

    async getSecuritySummary(): Promise<AccountSecuritySummary> {
      return toSecuritySummary(
        await api.get<SummaryWire>(endpoints.auth.securitySummary, QUIET),
      );
    },

    /** Every sign-in; the page filters by status. */
    async listSessions(): Promise<AccountSession[]> {
      const wire = await api.get<SessionWire[]>(endpoints.auth.sessions, QUIET);
      return wire.map(toSession);
    },

    async listActivity(cursor?: string | null): Promise<AccountActivityPage> {
      const query = cursor ? `?cursor=${encodeURIComponent(cursor)}` : "";
      return toActivityPage(
        await api.get<ActivityPageWire>(
          `${endpoints.auth.securityActivity}${query}`,
          QUIET,
        ),
      );
    },

    /** Answers 200 with no body; revoking the current session signs this device out. */
    async revokeSession(sessionId: string): Promise<void> {
      await api.post<void>(endpoints.auth.sessionRevoke(sessionId), {}, QUIET);
    },

    /** Needs a `RevokeOtherSessions` proof; answers how many other devices were signed out. */
    async revokeOtherSessions(stepUpToken: string): Promise<number> {
      const wire = await api.post<{ revokedCount?: number } | null>(
        endpoints.auth.sessionsRevokeOthers,
        { stepUpToken },
        QUIET,
      );
      return wire?.revokedCount ?? 0;
    },

    /** Needs an `EnrollMfa` proof (single use). */
    async startTwoFactor(stepUpToken: string): Promise<TwoFactorEnrollment> {
      const wire = await api.post<{
        mfaMethodId?: string;
        secret?: string | null;
        otpAuthUri?: string | null;
      }>(endpoints.auth.mfaEnrollmentStart, { stepUpToken }, QUIET);
      return {
        methodId: wire.mfaMethodId ?? "",
        secret: wire.secret ?? "",
        otpAuthUri: wire.otpAuthUri ?? "",
      };
    },

    /**
     * Activates the authenticator with its own `EnrollMfa` proof (single use); the
     * recovery codes are shown once, and every other device was signed out.
     */
    async verifyTwoFactor(
      methodId: string,
      code: string,
      stepUpToken: string,
    ): Promise<TwoFactorActivation> {
      const wire = await api.post<{
        recoveryCodes?: string[] | null;
        otherSessionsEnded?: number;
      }>(
        endpoints.auth.mfaEnrollmentVerify,
        { mfaMethodId: methodId, code, stepUpToken },
        QUIET,
      );
      return {
        recoveryCodes: wire.recoveryCodes ?? [],
        otherSessionsEnded: wire.otherSessionsEnded ?? 0,
      };
    },

    async getStepUpRequirement(
      purpose: StepUpPurpose,
    ): Promise<StepUpRequirement> {
      return toStepUpRequirement(
        await api.post(endpoints.auth.stepUpRequirement, { purpose }, QUIET),
      );
    },

    /**
     * Starts confirming with a linked provider and answers where the browser goes next (the provider's page).
     * A POST behind the CSRF check, so no link or form on another site can start it. The way back is the
     * backend's: it keeps the proof in an httpOnly cookie and returns to `returnUrl` (an internal path),
     * adding `stepUpResult=failed` when it could not. A handover names its `target`: the proof is refused
     * for any other workspace or person.
     */
    async startProviderStepUp(
      provider: string,
      purpose: StepUpPurpose,
      returnUrl: string,
      target?: StepUpTarget,
    ): Promise<string> {
      const wire = await api.post<{ authorizationUrl?: string | null }>(
        endpoints.auth.oauthStepUpStart(provider),
        { purpose, returnUrl, ...target },
        QUIET,
      );
      return wire.authorizationUrl ?? "";
    },

    /**
     * Where the browser goes to link a provider (a path under the API base): the backend spends the
     * proof, sends the person to the provider, and returns to `returnUrl` (an internal path) with
     * `link=linked|already|collision|failed&provider=...` added.
     */
    providerLinkPath(
      provider: string,
      stepUpToken: string,
      returnUrl: string,
    ): string {
      return `${endpoints.auth.oauthLinkStart(provider)}?stepUpToken=${encodeURIComponent(stepUpToken)}&returnUrl=${encodeURIComponent(returnUrl)}`;
    },

    /** Removes a linked provider; the proof is spent. Refused (409) when it is the last way to sign in. */
    async unlinkProvider(provider: string, stepUpToken: string): Promise<void> {
      await api.post(
        endpoints.auth.oauthUnlink(provider),
        { stepUpToken },
        QUIET,
      );
    },

    /** Reads, once, the proof(s) the provider re-authentication left; enrollment gets a second for its activation. */
    async claimProviderStepUp(): Promise<{
      proof: string;
      spare: string;
    }> {
      const wire = await api.post<{
        proofToken?: string | null;
        spareProofToken?: string | null;
      }>(endpoints.auth.stepUpClaimProvider, {}, QUIET);
      return {
        proof: wire.proofToken ?? "",
        spare: wire.spareProofToken ?? "",
      };
    },

    /** The single-use proof of a second-factor answer. */
    async completeStepUpWithCode(
      purpose: StepUpPurpose,
      challengeToken: string,
      code: string,
      target?: StepUpTarget,
    ): Promise<string> {
      const wire = await api.post<{ proofToken?: string | null }>(
        endpoints.auth.stepUpCompleteMfa,
        { purpose, challengeToken, code, ...target },
        QUIET,
      );
      return wire.proofToken ?? "";
    },

    async completeStepUpWithPassword(
      purpose: StepUpPurpose,
      password: string,
      target?: StepUpTarget,
    ): Promise<string> {
      const wire = await api.post<{ proofToken?: string | null }>(
        endpoints.auth.stepUpCompletePassword,
        { purpose, password, ...target },
        QUIET,
      );
      return wire.proofToken ?? "";
    },

    /**
     * Answers 200 with no body. The producer then ends every session of the
     * person, this one included, and emails them; the step-up proof
     * (`ChangePassword`) is required only while two-factor is on.
     */
    async changePassword(input: {
      currentPassword: string;
      newPassword: string;
      stepUpToken?: string;
    }): Promise<void> {
      await api.post<void>(endpoints.auth.changePassword, input, QUIET);
    },

    /** A first password for a person who signs in with a provider; the proof is a `ChangePassword` one. */
    async setFirstPassword(input: {
      newPassword: string;
      stepUpToken: string;
    }): Promise<void> {
      await api.post<void>(endpoints.auth.setPassword, input, QUIET);
    },

    /**
     * Asks for a new sign-in email (`ChangeSecurityIdentity` proof). The producer answers the same for a free
     * and a taken address; the link goes to the new inbox and the old address keeps working until it is opened.
     */
    async requestEmailChange(input: {
      email: string;
      stepUpToken: string;
    }): Promise<{ pendingEmail: string | null }> {
      const wire = await api.post<{ pendingEmail?: string | null }>(
        endpoints.users.email,
        input,
        QUIET,
      );
      return { pendingEmail: wire.pendingEmail ?? null };
    },

    /** The Account's MFA requirement (every member reads it) and whether the caller is the Account Owner who may change it. */
    async getAccountMfaPolicy(): Promise<{
      required: boolean;
      canManage: boolean;
    }> {
      const wire = await api.get<{ requireMfa?: boolean; canManage?: boolean }>(
        endpoints.accounts.securityPolicy,
        { ...PAGE_QUIET, headers: await accountHeader() },
      );
      return {
        required: wire?.requireMfa === true,
        canManage: wire?.canManage === true,
      };
    },

    /** Only the Account Owner may: Admin and Member answer 403. */
    async setAccountMfaPolicy(required: boolean): Promise<void> {
      await api.put<void>(
        endpoints.accounts.mfaPolicy,
        { required },
        { ...PAGE_QUIET, headers: await accountHeader() },
      );
    },

    /** `myRole` is null for a person who reaches the Account only through a workspace. */
    getCurrentAccount: currentAccount,

    // Anyone but an Owner or Admin gets the Account alone; only the Owner reads the plan.
    async getAdminOverview(workspaceId: string): Promise<AccountAdminOverview> {
      const options = { ...PAGE_QUIET, headers: await accountHeader() };
      const summary = await currentAccount();
      const myRole = summary.myRole;
      if (myRole !== "Owner" && myRole !== "Admin")
        return {
          account: summary,
          workspaces: [],
          roles: { builtIn: BUILT_IN_ROLES, customActive: 0, archived: 0 },
          plan: null,
          activity: [],
        };

      const [workspaces, roles, activity, plan] = await Promise.all([
        api.get<
          {
            id?: string;
            name?: string;
            memberCount?: number | null;
            isArchived?: boolean;
          }[]
        >(endpoints.accounts.workspaces(summary.id), options),
        api.get<{ roles?: { status?: string }[] }>(
          endpoints.accounts.roles,
          options,
        ),
        api.get<{ items?: RoleActivityRow[] }>(
          `${endpoints.accounts.roleActivity}?limit=${ACTIVITY_SHOWN}`,
          options,
        ),
        myRole === "Owner"
          ? api
              .get<{
                currentPlan?: {
                  name?: string;
                  limits?: {
                    code?: string;
                    isUnlimited?: boolean;
                    limit?: number | null;
                  }[];
                };
              }>(endpoints.workspaces.billingPlan(workspaceId), PAGE_QUIET)
              .catch(() => null)
          : Promise.resolve(null),
      ]);

      const customRoles = plan?.currentPlan?.limits?.find(
        (l) => l.code === "CUSTOM_ROLES",
      );
      return {
        account: summary,
        workspaces: (workspaces ?? [])
          .filter((w) => w.isArchived !== true)
          .map((w) => ({
            id: w.id ?? "",
            name: w.name ?? "",
            memberCount: w.memberCount ?? null,
          })),
        roles: {
          builtIn: BUILT_IN_ROLES,
          customActive: (roles?.roles ?? []).filter(
            (r) => r.status !== "Archived",
          ).length,
          archived: (roles?.roles ?? []).filter((r) => r.status === "Archived")
            .length,
        },
        plan: plan?.currentPlan?.name
          ? {
              name: plan.currentPlan.name,
              customRoles:
                customRoles !== undefined &&
                (customRoles.isUnlimited === true ||
                  (customRoles.limit ?? 0) > 0),
            }
          : null,
        activity: roleActivityOf(activity?.items),
      };
    },

    /** One page of the Account trail and the custom role trail together, newest first. */
    async getAuditPage(
      area: AccountAuditArea,
      from: string | null,
      cursor: AccountAuditCursor | null,
    ): Promise<AccountAuditPage> {
      const kinds = AREA_KINDS[area];
      const at = cursor ?? {
        account: kinds === null ? null : { before: null },
        role: area === "all" || area === "roles" ? { before: null } : null,
      };
      const options = { ...PAGE_QUIET, headers: await accountHeader() };
      const [account, role] = await Promise.all([
        at.account
          ? api
              .get<{
                items?: {
                  id?: string;
                  kind?: string;
                  actorName?: string | null;
                  actorSource?: string | null;
                  summary?: string;
                  occurredAt?: string;
                }[];
                hasMore?: boolean;
              }>(
                `${endpoints.accounts.audit}?${query({
                  kind: kinds ?? [],
                  from,
                  before: at.account.before,
                  limit: String(AUDIT_PAGE),
                })}`,
                options,
              )
              .then((page) => ({
                hasMore: page?.hasMore === true,
                items: (page?.items ?? []).flatMap((c): AccountAuditEntry[] => {
                  const kind = ACCOUNT_CHANGES.find((k) => k === c.kind);
                  return kind && c.id && c.occurredAt
                    ? [
                        {
                          source: "account",
                          id: c.id,
                          kind,
                          actorName: c.actorName ?? null,
                          actorSource:
                            c.actorSource === "PaymentProvider" ||
                            c.actorSource === "Operator"
                              ? c.actorSource
                              : null,
                          summary: c.summary ?? "",
                          occurredAt: c.occurredAt,
                        },
                      ]
                    : [];
                }),
              }))
          : Promise.resolve(null),
        at.role
          ? api
              .get<{ items?: RoleActivityRow[]; hasMore?: boolean }>(
                `${endpoints.accounts.roleActivity}?${query({
                  from,
                  before: at.role.before,
                  limit: String(AUDIT_PAGE),
                })}`,
                options,
              )
              .then((page) => ({
                hasMore: page?.hasMore === true,
                items: roleActivityOf(page?.items).map(
                  (entry): AccountAuditEntry => ({ source: "role", ...entry }),
                ),
              }))
          : Promise.resolve(null),
      ]);
      return mergeAuditPage(at, account, role, AUDIT_PAGE);
    },

    /** The Account's custom roles, active and archived. Owner or Admin only: anyone else answers 403. */
    async getCustomRoles(): Promise<CustomRole[]> {
      return parseCustomRoles(
        await api.get<unknown>(endpoints.accounts.roles, {
          ...PAGE_QUIET,
          headers: await accountHeader(),
        }),
      );
    },

    async getRoleUsage(roleId: string): Promise<RoleUsage> {
      return parseRoleUsage(
        await api.get<unknown>(endpoints.accounts.roleUsage(roleId), {
          ...PAGE_QUIET,
          headers: await accountHeader(),
        }),
      );
    },

    /** `idempotencyKey` belongs to one draft: a retry after a lost answer replays the same create. */
    async createCustomRole(
      draft: RoleDraft,
      idempotencyKey: string,
    ): Promise<CustomRole> {
      const [role] = parseCustomRoles({
        roles: [
          await api.post<unknown>(
            endpoints.accounts.roles,
            {
              name: draft.name.trim(),
              description: draft.description.trim() || null,
              baseRole: draft.baseRole,
              addedActions: draft.added,
              removedActions: draft.removed,
            },
            { ...PAGE_QUIET, headers: await accountHeader(), idempotencyKey },
          ),
        ],
      });
      if (!role) throw new Error("The created role came back without an id.");
      return role;
    },

    /** A stale `expectedVersion` is refused with 412 and nothing changes. */
    async updateCustomRole(
      roleId: string,
      expectedVersion: number,
      draft: RoleDraft,
      idempotencyKey: string,
    ): Promise<CustomRole> {
      const [role] = parseCustomRoles({
        roles: [
          await api.patch<unknown>(
            endpoints.accounts.role(roleId),
            {
              expectedVersion,
              name: draft.name.trim(),
              description: draft.description.trim() || null,
              addedActions: draft.added,
              removedActions: draft.removed,
            },
            { ...PAGE_QUIET, headers: await accountHeader(), idempotencyKey },
          ),
        ],
      });
      if (!role) throw new Error("The saved role came back without an id.");
      return role;
    },

    /** A held role needs a destination; a role nobody holds archives with none. */
    async archiveCustomRole(
      role: CustomRole,
      destination: ArchiveDestination | null,
      idempotencyKey: string,
    ): Promise<void> {
      await api.post<unknown>(
        endpoints.accounts.roleArchive(role.id),
        {
          expectedVersion: role.version,
          moveToRoleId:
            destination?.kind === "role" ? destination.roleId : null,
          moveToBase: destination?.kind === "base",
        },
        { ...PAGE_QUIET, headers: await accountHeader(), idempotencyKey },
      );
    },

    async getPermissionCatalog(): Promise<PermissionCatalogAction[]> {
      return parsePermissionCatalog(
        await api.get<unknown>(
          endpoints.accounts.permissionCatalog,
          PAGE_QUIET,
        ),
      );
    },

    /** The Account's single sign-on setup. Owner only: anyone else answers 403. The secret is never in the answer. */
    async getSso(): Promise<SsoSettings> {
      return parseSsoSettings(
        await api.get<unknown>(endpoints.accounts.sso, {
          ...PAGE_QUIET,
          headers: await accountHeader(),
        }),
      );
    },

    /** The Account's directory provisioning setup; the token is never in it. */
    async getScim(): Promise<ScimSettings> {
      return parseScimSettings(
        await api.get<unknown>(endpoints.accounts.scim, {
          ...PAGE_QUIET,
          headers: await accountHeader(),
        }),
      );
    },

    /** Turns provisioning on or rotates the token. The answer is the only place the token ever appears. */
    async issueScimToken(): Promise<ScimToken> {
      return parseScimToken(
        await api.post<unknown>(
          endpoints.accounts.scimToken,
          {},
          { ...PAGE_QUIET, headers: await accountHeader() },
        ),
      );
    },

    async revokeScimToken(): Promise<void> {
      await api.delete<void>(endpoints.accounts.scimToken, {
        ...PAGE_QUIET,
        headers: await accountHeader(),
      });
    },

    async setScimWorkspaces(
      workspaceIds: readonly string[],
      role: ScimWorkspaceRole,
    ): Promise<void> {
      await api.put<void>(
        endpoints.accounts.scimWorkspaces,
        { workspaceIds, role },
        { ...PAGE_QUIET, headers: await accountHeader() },
      );
    },

    /** Saves (or replaces) the one provider; the answer says whether it is Active or still a Draft and why. */
    async saveSsoProvider(input: SsoProviderInput): Promise<SsoProviderSaved> {
      return parseSsoProviderSaved(
        await api.put<unknown>(endpoints.accounts.ssoProvider, input, {
          ...PAGE_QUIET,
          headers: await accountHeader(),
        }),
      );
    },

    async removeSsoProvider(): Promise<void> {
      await api.delete<void>(endpoints.accounts.ssoProvider, {
        ...PAGE_QUIET,
        headers: await accountHeader(),
      });
    },

    /** Adding a domain this Account already has answers the existing row. */
    async addSsoDomain(domain: string): Promise<SsoDomain> {
      return parseSsoDomain(
        await api.post<unknown>(
          endpoints.accounts.ssoDomains,
          { domain },
          { ...PAGE_QUIET, headers: await accountHeader() },
        ),
      );
    },

    /** A DNS miss is not an error: the row comes back still Pending. */
    async verifySsoDomain(domainId: string): Promise<SsoDomain> {
      return parseSsoDomain(
        await api.post<unknown>(
          endpoints.accounts.ssoDomainVerify(domainId),
          undefined,
          { ...PAGE_QUIET, headers: await accountHeader() },
        ),
      );
    },

    async removeSsoDomain(domainId: string): Promise<void> {
      await api.delete<void>(endpoints.accounts.ssoDomain(domainId), {
        ...PAGE_QUIET,
        headers: await accountHeader(),
      });
    },

    /** 409 `accounts.sso.not-ready` until the provider is Active and a domain is Verified. */
    async setSsoRequired(required: boolean): Promise<void> {
      await api.put<void>(
        endpoints.accounts.ssoRequire,
        { required },
        { ...PAGE_QUIET, headers: await accountHeader() },
      );
    },

    /** The Accounts the person is an active member of, one bounded page (the server names no Account for it). */
    async listMyAccounts(cursor?: string): Promise<MyAccountPage> {
      return parseMyAccountPage(
        await api.get<unknown>(
          cursor
            ? `${endpoints.accounts.list}?${query({ cursor })}`
            : endpoints.accounts.list,
          PAGE_QUIET,
        ),
      );
    },

    /**
     * Creates a Team Account the person owns. The Idempotency-Key makes a retry return the first Account; a taken address
     * answers 409 `accounts.account.slug-taken`, the 11th owned Account 409 `accounts.account.limit-reached`, an
     * unconfirmed email 403.
     */
    async createAccount(
      input: CreateAccountInput,
      idempotencyKey: string,
    ): Promise<MyAccount> {
      const wire = await api.post<unknown>(
        endpoints.accounts.list,
        { name: input.name, slug: input.slug },
        { ...PAGE_QUIET, idempotencyKey },
      );
      return parseMyAccountPage({ items: [wire] }).items[0] as MyAccount;
    },

    /**
     * The name of the plan an Account is on, which only its Owner and Admin may read. Billing owns the answer;
     * a refusal (403, 404) or any failure means there is nothing to show, so it is `null` and never an error.
     */
    async getPlanLabel(accountId: string): Promise<AccountPlanLabel | null> {
      try {
        const wire = await api.get<{ name?: unknown; tier?: unknown }>(
          endpoints.accounts.planLabel(accountId),
          PAGE_QUIET,
        );
        return typeof wire?.name === "string" && wire.name !== ""
          ? {
              name: wire.name,
              tier: typeof wire.tier === "string" ? wire.tier : "",
            }
          : null;
      } catch {
        return null;
      }
    },

    /** The Account with its status and version (the version a rename quotes). */
    async getAccountInfo(): Promise<AccountInfo> {
      return parseAccountInfo(
        await api.get<unknown>(endpoints.accounts.current, {
          ...PAGE_QUIET,
          headers: await accountHeader(),
        }),
      );
    },

    /** Owner or Admin; a stale version answers 412, a Closed Account 403 `account.suspended`. */
    async renameAccount(name: string, expectedVersion: number): Promise<void> {
      await api.put<void>(
        endpoints.accounts.rename,
        { name, expectedVersion },
        { ...PAGE_QUIET, headers: await accountHeader() },
      );
    },

    /** Owner or Admin; an empty value clears it; a stale version answers 412. */
    async setLegalName(
      legalName: string,
      expectedVersion: number,
    ): Promise<void> {
      await api.put<void>(
        endpoints.accounts.legalName,
        { legalName, expectedVersion },
        { ...PAGE_QUIET, headers: await accountHeader() },
      );
    },

    /** Owner and Admin only. */
    async listMembers(
      filter: AccountMemberQuery = {},
    ): Promise<AccountMemberPage> {
      const qs = query({
        search: filter.search?.trim() || null,
        role: filter.role || null,
        status: filter.status || null,
        cursor: filter.cursor ?? null,
      });
      const wire = await api.get<unknown>(
        qs ? `${endpoints.accounts.members}?${qs}` : endpoints.accounts.members,
        { ...PAGE_QUIET, headers: await accountHeader() },
      );
      return parseMemberPage(wire);
    },

    async changeMemberRole(
      memberId: string,
      role: string,
      expectedVersion: number,
    ): Promise<void> {
      await api.put<void>(
        endpoints.accounts.memberRole(memberId),
        { role, expectedVersion },
        { ...PAGE_QUIET, headers: await accountHeader() },
      );
    },

    async setMemberStatus(
      memberId: string,
      action: MemberAction,
      expectedVersion: number,
    ): Promise<void> {
      await api.put<void>(
        endpoints.accounts.memberStatus(memberId),
        { action, expectedVersion },
        { ...PAGE_QUIET, headers: await accountHeader() },
      );
    },

    /** Owner only, with a fresh step-up proof: the target becomes Owner, the caller steps down to Admin unless they keep the role. */
    async transferOwnership(
      memberId: string,
      input: {
        keepOwnerRole: boolean;
        expectedVersion: number;
        stepUpToken: string;
      },
    ): Promise<void> {
      await api.post<void>(endpoints.accounts.memberTransfer(memberId), input, {
        ...PAGE_QUIET,
        headers: await accountHeader(),
      });
    },

    async listInvitations(): Promise<AccountInvitation[]> {
      const wire = await api.get<unknown[]>(endpoints.accounts.invitations, {
        ...PAGE_QUIET,
        headers: await accountHeader(),
      });
      return (wire ?? []).map(parseInvitation);
    },

    /** The link token comes back only here: it is not readable again. */
    async invitePerson(input: InviteInput): Promise<InviteResult> {
      return parseInviteResult(
        await api.post<unknown>(endpoints.accounts.invitations, input, {
          ...PAGE_QUIET,
          headers: await accountHeader(),
        }),
      );
    },

    async revokeInvitation(
      invitationId: string,
      expectedVersion: number,
    ): Promise<void> {
      await api.post<void>(
        endpoints.accounts.invitationRevoke(invitationId),
        { expectedVersion },
        { ...PAGE_QUIET, headers: await accountHeader() },
      );
    },

    /** The signed-in person accepts; every refusal is one 404 `accounts.invitation.invalid`. No Account header: the person is not in it yet. */
    async acceptInvitation(
      token: string,
    ): Promise<{ accountId: string; alreadyMember: boolean }> {
      const wire = await api.post<{
        accountId?: string;
        alreadyMember?: boolean;
      }>(endpoints.accounts.invitationAccept, { token }, PAGE_QUIET);
      return {
        accountId: wire?.accountId ?? "",
        alreadyMember: wire?.alreadyMember === true,
      };
    },

    /** Owner only. */
    async getLifecycle(): Promise<AccountLifecycle> {
      return parseLifecycle(
        await api.get<unknown>(endpoints.accounts.lifecycle, {
          ...PAGE_QUIET,
          headers: await accountHeader(),
        }),
      );
    },

    async closeAccount(input: {
      confirmName: string;
      expectedVersion: number;
      stepUpToken: string;
    }): Promise<void> {
      await api.post<void>(endpoints.accounts.lifecycleClose, input, {
        ...PAGE_QUIET,
        headers: await accountHeader(),
      });
    },

    async reopenAccount(input: {
      expectedVersion: number;
      stepUpToken: string;
      reason?: string;
    }): Promise<void> {
      await api.post<void>(endpoints.accounts.lifecycleReopen, input, {
        ...PAGE_QUIET,
        headers: await accountHeader(),
      });
    },

    async getRegion(): Promise<AccountRegion> {
      return parseRegion(
        await api.get<unknown>(endpoints.accounts.region, {
          ...PAGE_QUIET,
          headers: await accountHeader(),
        }),
      );
    },

    /** Existing data does not move: only new data defaults to the region. */
    async setRegion(
      regionCode: string,
      expectedVersion: number,
    ): Promise<void> {
      await api.put<void>(
        endpoints.accounts.region,
        { regionCode, expectedVersion },
        { ...PAGE_QUIET, headers: await accountHeader() },
      );
    },

    async listRoutes(): Promise<AccountRoutes> {
      return parseRoutes(
        await api.get<unknown>(endpoints.accounts.routes, {
          ...PAGE_QUIET,
          headers: await accountHeader(),
        }),
      );
    },

    async createRoute(input: {
      slug: string;
      workspaceId?: string;
      isDefault: boolean;
    }): Promise<WorkspaceRoute> {
      return parseRoute(
        await api.post<unknown>(endpoints.accounts.routes, input, {
          ...PAGE_QUIET,
          headers: await accountHeader(),
        }),
      );
    },

    async changeRoute(
      routeId: string,
      change: RouteChange,
      expectedVersion: number,
      workspaceId?: string,
    ): Promise<void> {
      await api.post<void>(
        endpoints.accounts.routeChange(routeId),
        { change, workspaceId, expectedVersion },
        { ...PAGE_QUIET, headers: await accountHeader() },
      );
    },

    /** Owner only; the domain must be Verified. */
    async setDomainAutoJoin(
      domainId: string,
      enabled: boolean,
      expectedVersion: number,
    ): Promise<void> {
      await api.put<void>(
        endpoints.accounts.ssoDomainAutoJoin(domainId),
        { enabled, expectedVersion },
        { ...PAGE_QUIET, headers: await accountHeader() },
      );
    },

    async disableTwoFactor(stepUpToken: string): Promise<void> {
      await api.post<void>(endpoints.auth.mfaDisable, { stepUpToken }, QUIET);
    },

    async regenerateRecoveryCodes(
      stepUpToken: string,
    ): Promise<readonly string[]> {
      const wire = await api.post<{ recoveryCodes?: string[] | null }>(
        endpoints.auth.mfaRecoveryCodes,
        { stepUpToken },
        QUIET,
      );
      return wire.recoveryCodes ?? [];
    },
  };
}

export type AccountService = ReturnType<typeof createAccountService>;

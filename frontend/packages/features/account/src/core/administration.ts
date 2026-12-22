/**
 * Account administration writes: the account's name, its people and invitations, the
 * close/reopen lifecycle, the default region and the workspace routes. Every write quotes
 * the `version` it read; a stale one answers 412 and the page offers a reload.
 */
import type { AccountRoleName } from "./types/account";

export type AccountStatus = "Active" | "Suspended" | "Closed";
export type MemberStatus = "Active" | "Suspended";
export type MemberAction = "Suspend" | "Reactivate" | "Remove";

export interface AccountInfo {
  readonly id: string;
  readonly name: string;
  readonly slug: string;
  readonly legalName: string;
  readonly status: AccountStatus;
  readonly version: number;
  readonly myRole: AccountRoleName | null;
}

export interface AccountMember {
  readonly id: string;
  readonly userId: string;
  readonly name: string;
  readonly email: string;
  readonly role: AccountRoleName;
  readonly status: MemberStatus;
  readonly version: number;
  readonly isMe: boolean;
}

/** One page of the people list; `total` is the number of rows the filters match. */
export interface AccountMemberPage {
  readonly items: readonly AccountMember[];
  readonly nextCursor: string | null;
  readonly total: number;
}

/** What the people list is asked for; empty text means no filter. */
export interface AccountMemberQuery {
  readonly search?: string;
  readonly role?: AccountRoleName | "";
  readonly status?: "Active" | "Suspended" | "";
  readonly cursor?: string | null;
}

export interface AccountInvitation {
  readonly id: string;
  readonly email: string;
  readonly role: AccountRoleName;
  readonly status: string;
  readonly expiresAt: string;
  readonly createdAt: string;
  readonly version: number;
}

export interface InviteInput {
  readonly email: string;
  readonly role: AccountRoleName;
  readonly expiryDays: number;
}

/** `token` is the single-use link token, present only when the invitation was just created. */
export interface InviteResult {
  readonly invitation: AccountInvitation;
  readonly token: string | null;
  readonly existing: boolean;
}

export interface AccountLifecycle {
  readonly name: string;
  readonly status: AccountStatus;
  readonly version: number;
  readonly members: number;
  readonly pendingInvitations: number;
  readonly workspaces: number;
  readonly routes: number;
  readonly reopenWindowDays: number;
  readonly closedAt: string | null;
}

export interface AccountRegion {
  readonly defaultRegionCode: string | null;
  readonly version: number;
  readonly supported: readonly {
    readonly code: string;
    readonly name: string;
  }[];
}

export interface WorkspaceRoute {
  readonly id: string;
  readonly slug: string;
  readonly workspaceId: string | null;
  readonly isDefault: boolean;
  readonly version: number;
}

export interface RouteWorkspace {
  readonly id: string;
  readonly name: string;
  readonly slug: string;
  readonly status: string;
}

export interface AccountRoutes {
  readonly routes: readonly WorkspaceRoute[];
  readonly workspaces: readonly RouteWorkspace[];
}

export type RouteChange = "Link" | "Unlink" | "MakeDefault" | "Delete";

export const ASSIGNABLE_ROLES: readonly AccountRoleName[] = [
  "Owner",
  "Admin",
  "Member",
  "BillingAdmin",
  "SecurityAdmin",
];

/** What went wrong with a refused administration call, as the page tells it. */
export type AdminFailure =
  | "stale"
  | "forbidden"
  | "closed"
  | "not-found"
  | "step-up-required"
  | "step-up-invalid"
  | "last-owner"
  | "already-member"
  | "name-mismatch"
  | "unsupported-region"
  | "slug-taken"
  | "workspace-foreign"
  | "invalid"
  | "failed";

interface RefusalLike {
  readonly status?: number;
  readonly code?: unknown;
  readonly details?: {
    readonly errorCode?: unknown;
    readonly ruleCode?: unknown;
  } | null;
}

const BY_CODE: Readonly<Record<string, AdminFailure>> = {
  "account.suspended": "closed",
  "accounts.invitation.already-member": "already-member",
  "accounts.invitation.invalid": "not-found",
  "accounts.close.name-mismatch": "name-mismatch",
  "accounts.region.unsupported": "unsupported-region",
  "accounts.route.slug-taken": "slug-taken",
  "accounts.route.workspace-foreign": "workspace-foreign",
  "identity.security.step-up-required": "step-up-required",
  "identity.security.step-up-invalid": "step-up-invalid",
  "identity.security.step-up-invalid-code": "step-up-invalid",
  "identity.security.step-up-invalid-password": "step-up-invalid",
};

export function adminFailureOf(error: unknown): AdminFailure {
  const refusal = (error ?? {}) as RefusalLike;
  const codes = [
    refusal.code,
    refusal.details?.errorCode,
    refusal.details?.ruleCode,
  ].filter((c): c is string => typeof c === "string");
  for (const code of codes) {
    const known = BY_CODE[code];
    if (known) return known;
    if (/LastOwner/.test(code)) return "last-owner";
  }
  if (refusal.status === 412) return "stale";
  if (refusal.status === 403) return "forbidden";
  if (refusal.status === 404) return "not-found";
  if (refusal.status === 400 || refusal.status === 422) return "invalid";
  return "failed";
}

function row(wire: unknown, what: string): Record<string, unknown> {
  if (typeof wire !== "object" || wire === null || Array.isArray(wire))
    throw new Error(`accounts.malformed: ${what}`);
  return wire as Record<string, unknown>;
}

const str = (value: unknown): string =>
  typeof value === "string" ? value : "";
const num = (value: unknown): number => (typeof value === "number" ? value : 0);
const role = (value: unknown): AccountRoleName =>
  ASSIGNABLE_ROLES.find((r) => r === value) ?? "Member";
const status = (value: unknown): AccountStatus =>
  value === "Suspended" || value === "Closed" ? value : "Active";

export function parseAccountInfo(wire: unknown): AccountInfo {
  const a = row(wire, "account");
  return {
    id: str(a.id),
    name: str(a.name),
    slug: str(a.slug),
    legalName: str(a.legalName),
    status: status(a.status),
    version: num(a.version),
    myRole: ASSIGNABLE_ROLES.find((r) => r === a.myRole) ?? null,
  };
}

export function parseMember(wire: unknown): AccountMember {
  const m = row(wire, "member");
  return {
    id: str(m.id),
    userId: str(m.userId),
    name: str(m.name),
    email: str(m.email),
    role: role(m.role),
    status: m.status === "Suspended" ? "Suspended" : "Active",
    version: num(m.version),
    isMe: m.isMe === true,
  };
}

export function parseMemberPage(wire: unknown): AccountMemberPage {
  const p = row(wire, "member page");
  return {
    items: Array.isArray(p.items) ? p.items.map(parseMember) : [],
    nextCursor: typeof p.nextCursor === "string" ? p.nextCursor : null,
    total: num(p.total),
  };
}

export function parseInvitation(wire: unknown): AccountInvitation {
  const i = row(wire, "invitation");
  return {
    id: str(i.id),
    email: str(i.email),
    role: role(i.role),
    status: str(i.status),
    expiresAt: str(i.expiresAt),
    createdAt: str(i.createdAt),
    version: num(i.version),
  };
}

export function parseInviteResult(wire: unknown): InviteResult {
  const r = row(wire, "invite");
  return {
    invitation: parseInvitation(r.invitation),
    token: typeof r.token === "string" ? r.token : null,
    existing: r.existing === true,
  };
}

export function parseLifecycle(wire: unknown): AccountLifecycle {
  const l = row(wire, "lifecycle");
  return {
    name: str(l.name),
    status: status(l.status),
    version: num(l.version),
    members: num(l.members),
    pendingInvitations: num(l.pendingInvitations),
    workspaces: num(l.workspaces),
    routes: num(l.routes),
    reopenWindowDays: num(l.reopenWindowDays),
    closedAt: typeof l.closedAt === "string" ? l.closedAt : null,
  };
}

export function parseRegion(wire: unknown): AccountRegion {
  const r = row(wire, "region");
  const supported = Array.isArray(r.supported) ? r.supported : [];
  return {
    defaultRegionCode:
      typeof r.defaultRegionCode === "string" ? r.defaultRegionCode : null,
    version: num(r.version),
    supported: supported.map((s) => {
      const o = row(s, "region.supported");
      return { code: str(o.code), name: str(o.name) };
    }),
  };
}

export function parseRoute(wire: unknown): WorkspaceRoute {
  const r = row(wire, "route");
  return {
    id: str(r.id),
    slug: str(r.slug),
    workspaceId: typeof r.workspaceId === "string" ? r.workspaceId : null,
    isDefault: r.isDefault === true,
    version: num(r.version),
  };
}

export function parseRoutes(wire: unknown): AccountRoutes {
  const r = row(wire, "routes");
  const list = (value: unknown) => (Array.isArray(value) ? value : []);
  return {
    routes: list(r.routes).map(parseRoute),
    workspaces: list(r.workspaces).map((w) => {
      const o = row(w, "routes.workspace");
      return {
        id: str(o.id),
        name: str(o.name),
        slug: str(o.slug),
        status: str(o.status),
      };
    }),
  };
}

/** The link an invitation token is opened from (shown once, at creation). */
export function invitationLink(origin: string, token: string): string {
  return `${origin}/account-invitation?token=${encodeURIComponent(token)}`;
}

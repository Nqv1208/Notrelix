import { ASSIGNABLE_ROLES, type AccountStatus } from "./administration";
import type { AccountRoleName } from "./types/account";

/** One Account the signed-in person is an active member of, with their role there. */
export interface MyAccount {
  readonly id: string;
  readonly name: string;
  readonly slug: string;
  readonly type: string;
  /** Anything but Active is shown as unavailable. */
  readonly status: AccountStatus;
  readonly myRole: AccountRoleName;
}

export interface MyAccountPage {
  readonly items: readonly MyAccount[];
  /** `null` on the last page. */
  readonly nextCursor: string | null;
}

/** The plan an Account is on, as Billing names it. The tier tells the Enterprise tag from the others. */
export interface AccountPlanLabel {
  readonly name: string;
  readonly tier: string;
}

/** Only an Account Owner or Admin sees the plan label of an Account; everyone else sees nothing there. */
export function canSeePlanLabel(role: AccountRoleName): boolean {
  return role === "Owner" || role === "Admin";
}

const str = (value: unknown): string =>
  typeof value === "string" ? value : "";

function parseMyAccount(wire: unknown): MyAccount {
  if (typeof wire !== "object" || wire === null || Array.isArray(wire))
    throw new Error("accounts.malformed: my account");
  const a = wire as Record<string, unknown>;
  return {
    id: str(a.id),
    name: str(a.name),
    slug: str(a.slug),
    type: str(a.type),
    status:
      a.status === "Suspended" || a.status === "Closed" ? a.status : "Active",
    myRole: ASSIGNABLE_ROLES.find((r) => r === a.myRole) ?? "Member",
  };
}

export function parseMyAccountPage(wire: unknown): MyAccountPage {
  if (typeof wire !== "object" || wire === null || Array.isArray(wire))
    throw new Error("accounts.malformed: my account page");
  const p = wire as Record<string, unknown>;
  return {
    items: Array.isArray(p.items) ? p.items.map(parseMyAccount) : [],
    nextCursor: typeof p.nextCursor === "string" ? p.nextCursor : null,
  };
}

export const ACCOUNT_NAME_MAX = 160;
export const ACCOUNT_SLUG_MIN = 3;
export const ACCOUNT_SLUG_MAX = 63;
const SLUG_FORMAT = /^[a-z0-9]+(?:-[a-z0-9]+)*$/;

/** True for an address the producer accepts: 3 to 63 lowercase letters, digits and single hyphens. */
export function isAccountSlug(value: string): boolean {
  return (
    value.length >= ACCOUNT_SLUG_MIN &&
    value.length <= ACCOUNT_SLUG_MAX &&
    SLUG_FORMAT.test(value)
  );
}

/** The address a name suggests: no accents, lower case, hyphens between words; empty when the name has no letters or digits. */
export function slugFromName(name: string): string {
  return name
    .normalize("NFD")
    .replace(/[̀-ͯ]/g, "")
    .replace(/đ/gi, "d")
    .toLowerCase()
    .replace(/[^a-z0-9]+/g, "-")
    .replace(/^-+|-+$/g, "")
    .slice(0, ACCOUNT_SLUG_MAX)
    .replace(/-+$/g, "");
}

export interface CreateAccountInput {
  readonly name: string;
  /** `null` leaves the address to the producer, which makes one from the name. */
  readonly slug: string | null;
}

/** Why an Account was not created, as the form tells it. */
export type CreateAccountFailure =
  "slug-taken" | "limit" | "denied" | "invalid" | "failed";

interface RefusalLike {
  readonly status?: number;
  readonly code?: string;
  readonly details?: { errorCode?: string; ruleCode?: string };
}

export function createAccountFailureOf(error: unknown): CreateAccountFailure {
  const refusal = (error ?? {}) as RefusalLike;
  const codes = [
    refusal.code,
    refusal.details?.errorCode,
    refusal.details?.ruleCode,
  ];
  if (codes.includes("accounts.account.slug-taken")) return "slug-taken";
  if (codes.includes("accounts.account.limit-reached")) return "limit";
  if (refusal.status === 403) return "denied";
  if (refusal.status === 400 || refusal.status === 422) return "invalid";
  return "failed";
}

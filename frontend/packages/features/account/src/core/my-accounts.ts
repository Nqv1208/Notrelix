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

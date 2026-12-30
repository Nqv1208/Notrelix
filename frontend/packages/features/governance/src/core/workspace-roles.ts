/**
 * Custom roles as one workspace sees them: who holds which, and what a change of role gives or takes.
 * Framework-neutral: no React, no DOM.
 */

export type BuiltInRole = "Owner" | "Admin" | "Member" | "Guest";
export type BaselineCell = "allow" | "deny" | "level";

export interface WorkspaceCustomRole {
  readonly id: string;
  readonly name: string;
  readonly description: string | null;
  readonly baseRole: BuiltInRole;
  readonly status: "Active" | "Archived";
  readonly addedActions: readonly string[];
  readonly removedActions: readonly string[];
  /** Members holding the role in this workspace. */
  readonly holderIds: readonly string[];
}

export interface CatalogBaseline {
  readonly action: string;
  readonly baseline: Readonly<Record<BuiltInRole, BaselineCell>>;
}

const BASES: readonly BuiltInRole[] = ["Owner", "Admin", "Member", "Guest"];

function baseOf(value: unknown): BuiltInRole | null {
  return BASES.find((b) => b === value) ?? null;
}

function strings(value: unknown): string[] {
  return Array.isArray(value)
    ? value.filter((v): v is string => typeof v === "string")
    : [];
}

interface WorkspaceRoleWire {
  kind?: string | null;
  id?: string | null;
  name?: string | null;
  description?: string | null;
  baseRole?: string | null;
  status?: string | null;
  addedActions?: unknown;
  removedActions?: unknown;
  holderUserIds?: unknown;
}

/** The custom rows of the workspace roles list; built-in rows are described by the product. */
export function parseWorkspaceCustomRoles(
  body: unknown,
): WorkspaceCustomRole[] {
  const rows = (body as { roles?: WorkspaceRoleWire[] | null } | null)?.roles;
  return (rows ?? []).flatMap((row): WorkspaceCustomRole[] => {
    const baseRole = baseOf(row.baseRole);
    if (row.kind !== "Custom" || !row.id || !baseRole) return [];
    return [
      {
        id: row.id,
        name: row.name ?? "",
        description: row.description?.trim() ? row.description : null,
        baseRole,
        status: row.status === "Archived" ? "Archived" : "Active",
        addedActions: strings(row.addedActions),
        removedActions: strings(row.removedActions),
        holderIds: strings(row.holderUserIds),
      },
    ];
  });
}

export interface WorkspaceRoleList {
  readonly roles: readonly WorkspaceCustomRole[];
  /** False when the plan no longer includes custom roles: held ones stay, none can be given. */
  readonly enabled: boolean;
}

export function parseWorkspaceRoleList(body: unknown): WorkspaceRoleList {
  return {
    roles: parseWorkspaceCustomRoles(body),
    enabled:
      (body as { customRolesEnabled?: unknown } | null)?.customRolesEnabled ===
      true,
  };
}

function cellOf(value: unknown): BaselineCell {
  return value === "allow" || value === "level" ? value : "deny";
}

interface CatalogWire {
  action?: string | null;
  baseline?: Record<string, unknown> | null;
}

export function parseCatalogBaselines(body: unknown): CatalogBaseline[] {
  const rows = (body as { actions?: CatalogWire[] | null } | null)?.actions;
  return (rows ?? []).flatMap((row): CatalogBaseline[] => {
    if (!row.action) return [];
    const b = row.baseline ?? {};
    return [
      {
        action: row.action,
        baseline: {
          Owner: cellOf(b.owner),
          Admin: cellOf(b.admin),
          Member: cellOf(b.member),
          Guest: cellOf(b.guest),
        },
      },
    ];
  });
}

/** What a role grants: its base's actions (level-decided ones count as held), plus and minus its changes. */
export function grantsOfRole(
  catalog: readonly CatalogBaseline[],
  role: WorkspaceCustomRole | BuiltInRole,
): Set<string> {
  const base = typeof role === "string" ? role : role.baseRole;
  const held = new Set(
    catalog.filter((e) => e.baseline[base] !== "deny").map((e) => e.action),
  );
  if (typeof role !== "string") {
    for (const a of role.addedActions) held.add(a);
    for (const a of role.removedActions) held.delete(a);
  }
  return held;
}

/** The actions gained and lost moving from one role to another, in catalog order. */
export function grantChange(
  catalog: readonly CatalogBaseline[],
  from: WorkspaceCustomRole | BuiltInRole,
  to: WorkspaceCustomRole | BuiltInRole,
): { gained: string[]; lost: string[] } {
  const before = grantsOfRole(catalog, from);
  const after = grantsOfRole(catalog, to);
  const order = catalog.map((e) => e.action);
  return {
    gained: order.filter((a) => after.has(a) && !before.has(a)),
    lost: order.filter((a) => before.has(a) && !after.has(a)),
  };
}

/** The custom role a member holds here, if any. */
export function heldCustomRole(
  roles: readonly WorkspaceCustomRole[],
  memberId: string,
): WorkspaceCustomRole | null {
  return roles.find((r) => r.holderIds.includes(memberId)) ?? null;
}

export interface AccessStep {
  readonly order: number;
  readonly code: string;
  readonly outcome: "applies" | "allows" | "denies";
}

/** The server's answer to "why can this person do this?", in the order the engine reads the facts. */
export interface AccessExplanation {
  readonly allowed: boolean;
  readonly decision: string;
  readonly storedRole: BuiltInRole;
  readonly effectiveRole: BuiltInRole;
  readonly customRoleName: string | null;
  readonly sources: readonly string[];
  readonly steps: readonly AccessStep[];
}

const OUTCOMES = new Set(["applies", "allows", "denies"]);
const BUILT_IN_ROLES = new Set(["Owner", "Admin", "Member", "Guest"]);

export function parseAccessExplanation(raw: unknown): AccessExplanation {
  const data = (raw ?? {}) as Record<string, unknown>;
  const role = (value: unknown): BuiltInRole =>
    typeof value === "string" && BUILT_IN_ROLES.has(value)
      ? (value as BuiltInRole)
      : "Member";
  const steps = Array.isArray(data.steps) ? data.steps : [];
  return {
    allowed: data.allowed === true,
    decision: typeof data.decision === "string" ? data.decision : "",
    storedRole: role(data.storedRole),
    effectiveRole: role(data.effectiveRole),
    customRoleName:
      typeof data.customRoleName === "string" ? data.customRoleName : null,
    sources: Array.isArray(data.sources)
      ? data.sources.filter((s): s is string => typeof s === "string")
      : [],
    steps: steps
      .map((row) => (row ?? {}) as Record<string, unknown>)
      .filter(
        (row) =>
          typeof row.code === "string" &&
          typeof row.outcome === "string" &&
          OUTCOMES.has(row.outcome),
      )
      .map((row) => ({
        order: typeof row.order === "number" ? row.order : 0,
        code: row.code as string,
        outcome: row.outcome as AccessStep["outcome"],
      }))
      .sort((a, b) => a.order - b.order),
  };
}

export type AssignFailure =
  | "gone"
  | "frozen"
  | "archived"
  | "no-seat"
  | "seats-on-hold"
  | "billing-owner-only"
  | "forbidden"
  | "failed";

interface Refusal {
  status?: number;
  code?: string;
  ruleCode?: string;
  details?: { ruleCode?: string; errorCode?: string };
}

export function assignFailureOf(error: unknown): AssignFailure {
  const refusal = (error ?? {}) as Refusal;
  const codes = [
    refusal.ruleCode,
    refusal.details?.ruleCode,
    refusal.code,
    refusal.details?.errorCode,
  ];
  if (codes.includes("plan.feature_not_enabled")) return "frozen";
  if (codes.includes("Governance_Role_Archived")) return "archived";
  // A built-in role is refused by Workspaces, a custom one by Governance: the plan's reason is the same.
  if (
    codes.includes("Governance_Role_NoSeat") ||
    codes.includes("Workspaces_Member_SeatUnavailable")
  )
    return "no-seat";
  if (
    codes.includes("Governance_Role_SeatsOnHold") ||
    codes.includes("Workspaces_Member_SeatsOnHold")
  )
    return "seats-on-hold";
  if (codes.includes("Governance_Role_BillingOwnerOnly"))
    return "billing-owner-only";
  if (refusal.status === 403) return "forbidden";
  // The member left the workspace between the list and the write.
  if (refusal.status === 404) return "gone";
  return "failed";
}

/** Custom roles of an Account and the permission catalog they are composed from. */

export type BuiltInRole = "Owner" | "Admin" | "Member" | "Guest";

/** `level`: the board, page or Space level decides it, not the role. */
export type RoleBaselineCell = "allow" | "deny" | "level";

export type PermissionLevel = "account" | "workspace" | "resource";

export interface PermissionCatalogAction {
  readonly action: string;
  readonly area: string;
  readonly level: PermissionLevel;
  readonly canAdd: boolean;
  readonly canRemove: boolean;
  readonly locked: boolean;
  readonly baseline: Readonly<Record<BuiltInRole, RoleBaselineCell>>;
}

export type CustomRoleStatus = "Active" | "Archived";

export interface CustomRole {
  readonly id: string;
  readonly name: string;
  readonly description: string | null;
  readonly baseRole: BuiltInRole;
  readonly status: CustomRoleStatus;
  readonly addedActions: readonly string[];
  readonly removedActions: readonly string[];
  readonly version: number;
  readonly memberCount: number;
}

export const BUILT_IN_ROLES: readonly BuiltInRole[] = [
  "Owner",
  "Admin",
  "Member",
  "Guest",
];

const CELLS: readonly RoleBaselineCell[] = ["allow", "deny", "level"];
const LEVELS: readonly PermissionLevel[] = ["workspace", "account", "resource"];

function builtInOf(value: unknown): BuiltInRole | null {
  return BUILT_IN_ROLES.find((role) => role === value) ?? null;
}

function strings(value: unknown): string[] {
  return Array.isArray(value)
    ? value.filter((v): v is string => typeof v === "string")
    : [];
}

interface CustomRoleWire {
  id?: string;
  name?: string | null;
  description?: string | null;
  baseRole?: string | null;
  status?: string | null;
  addedActions?: unknown;
  removedActions?: unknown;
  version?: number;
  memberCount?: number;
}

/** A row without an id or a known base cannot be shown or edited, so it is dropped. */
export function parseCustomRoles(body: unknown): CustomRole[] {
  const rows = (body as { roles?: CustomRoleWire[] | null } | null)?.roles;
  return (rows ?? []).flatMap((row): CustomRole[] => {
    const baseRole = builtInOf(row.baseRole);
    if (!row.id || !baseRole) return [];
    return [
      {
        id: row.id,
        name: row.name ?? "",
        description: row.description?.trim() ? row.description : null,
        baseRole,
        status: row.status === "Archived" ? "Archived" : "Active",
        addedActions: strings(row.addedActions),
        removedActions: strings(row.removedActions),
        version: row.version ?? 0,
        memberCount: row.memberCount ?? 0,
      },
    ];
  });
}

interface CatalogWire {
  action?: string | null;
  area?: string | null;
  level?: string | null;
  canAdd?: boolean;
  canRemove?: boolean;
  locked?: boolean;
  baseline?: Partial<Record<Lowercase<BuiltInRole>, string | null>> | null;
}

function cellOf(value: unknown): RoleBaselineCell {
  return CELLS.find((cell) => cell === value) ?? "deny";
}

export function parsePermissionCatalog(
  body: unknown,
): PermissionCatalogAction[] {
  const rows = (body as { actions?: CatalogWire[] | null } | null)?.actions;
  return (rows ?? []).flatMap((row): PermissionCatalogAction[] => {
    if (!row.action || !row.area) return [];
    const baseline = row.baseline ?? {};
    return [
      {
        action: row.action,
        area: row.area,
        level: LEVELS.find((level) => level === row.level) ?? "workspace",
        canAdd: row.canAdd === true,
        canRemove: row.canRemove === true,
        locked: row.locked === true,
        baseline: {
          Owner: cellOf(baseline.owner),
          Admin: cellOf(baseline.admin),
          Member: cellOf(baseline.member),
          Guest: cellOf(baseline.guest),
        },
      },
    ];
  });
}

/** Catalog areas in the order the catalog first names them, each with its actions. */
export function groupByArea(
  catalog: readonly PermissionCatalogAction[],
): { area: string; actions: PermissionCatalogAction[] }[] {
  const groups = new Map<string, PermissionCatalogAction[]>();
  for (const entry of catalog) {
    const list = groups.get(entry.area) ?? [];
    list.push(entry);
    groups.set(entry.area, list);
  }
  return [...groups].map(([area, actions]) => ({ area, actions }));
}

export const ROLE_NAME_MAX = 60;

/** The bases a custom role may start from; the Owner never holds one. */
export const ROLE_BASES: readonly Exclude<BuiltInRole, "Owner">[] = [
  "Admin",
  "Member",
  "Guest",
];

/**
 * How one action behaves for a role on this base, as the server judges it: Owner-only actions are
 * locked; a base holds an action unless its cell is deny; a role adds only what the base lacks and the
 * catalog lets it add (never on a Guest base), and removes only what the base holds and the catalog lets go.
 */
export type ActionRule =
  "owner-only" | "always" | "guest-capped" | "not-addable" | "toggle";

export function actionRule(
  entry: PermissionCatalogAction,
  base: BuiltInRole,
): ActionRule {
  if (entry.locked) return "owner-only";
  const held = entry.baseline[base] !== "deny";
  if (held) return entry.canRemove ? "toggle" : "always";
  if (base === "Guest") return "guest-capped";
  return entry.canAdd ? "toggle" : "not-addable";
}

export function baseHolds(
  entry: PermissionCatalogAction,
  base: BuiltInRole,
): boolean {
  return entry.baseline[base] !== "deny";
}

export interface RoleDraft {
  readonly name: string;
  readonly description: string;
  readonly baseRole: Exclude<BuiltInRole, "Owner"> | null;
  readonly added: readonly string[];
  readonly removed: readonly string[];
}

/** Turning an action on or off, recorded as a change from the base only when it differs. */
export function toggleAction(
  draft: RoleDraft,
  entry: PermissionCatalogAction,
  on: boolean,
): RoleDraft {
  if (!draft.baseRole) return draft;
  const held = baseHolds(entry, draft.baseRole);
  const added = draft.added.filter((a) => a !== entry.action);
  const removed = draft.removed.filter((a) => a !== entry.action);
  if (on && !held) added.push(entry.action);
  if (!on && held) removed.push(entry.action);
  return { ...draft, added, removed };
}

export function isOn(
  draft: RoleDraft,
  entry: PermissionCatalogAction,
): boolean {
  if (draft.added.includes(entry.action)) return true;
  if (draft.removed.includes(entry.action)) return false;
  return draft.baseRole ? baseHolds(entry, draft.baseRole) : false;
}

export type RoleDraftProblem =
  | "name-required"
  | "name-too-long"
  | "name-taken"
  | "base-required"
  | "no-changes";

/** The problems the page can see itself, in the order the form shows them. */
export function draftProblems(
  draft: RoleDraft,
  takenNames: readonly string[],
): RoleDraftProblem[] {
  const problems: RoleDraftProblem[] = [];
  const name = draft.name.trim();
  if (!name) problems.push("name-required");
  else if (name.length > ROLE_NAME_MAX) problems.push("name-too-long");
  else if (
    takenNames.some(
      (taken) => taken.trim().toLowerCase() === name.toLowerCase(),
    )
  )
    problems.push("name-taken");
  if (!draft.baseRole) problems.push("base-required");
  else if (draft.added.length === 0 && draft.removed.length === 0)
    problems.push("no-changes");
  return problems;
}

export type RoleSaveFailure =
  | "name-taken"
  | "stale"
  | "no-changes"
  | "limit"
  | "plan"
  | "archived"
  | "forbidden"
  | "invalid"
  | "failed";

interface RoleRefusal {
  readonly status?: number;
  readonly code?: unknown;
  readonly ruleCode?: unknown;
  readonly details?: {
    readonly errorCode?: unknown;
    readonly ruleCode?: unknown;
  } | null;
}

const ROLE_FAILURE_BY_CODE: Readonly<Record<string, RoleSaveFailure>> = {
  "governance.role.name_taken": "name-taken",
  Governance_Role_NoChanges: "no-changes",
  Governance_Role_LimitReached: "limit",
  Governance_Role_Archived: "archived",
  "plan.feature_not_enabled": "plan",
};

/** A business rule refusal names itself in `ruleCode`; a conflict or a plan refusal in `errorCode`. */
export function roleSaveFailureOf(error: unknown): RoleSaveFailure {
  const refusal = (error ?? {}) as RoleRefusal;
  const codes = [
    refusal.ruleCode,
    refusal.details?.ruleCode,
    refusal.code,
    refusal.details?.errorCode,
  ].filter((c): c is string => typeof c === "string");
  const known = codes.map((c) => ROLE_FAILURE_BY_CODE[c]).find(Boolean);
  if (known) return known;
  if (refusal.status === 412) return "stale";
  if (refusal.status === 409) return "name-taken";
  if (refusal.status === 403) return "forbidden";
  return refusal.status === 422 || refusal.status === 400
    ? "invalid"
    : "failed";
}

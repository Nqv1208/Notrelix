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

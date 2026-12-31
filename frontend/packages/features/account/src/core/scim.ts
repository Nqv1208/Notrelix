/** The Account's directory provisioning (SCIM 2.0), Enterprise plan. The token is read once, when issued. */

export type ScimWorkspaceRole = "Member" | "Viewer";

export interface ScimSettings {
  readonly on: boolean;
  /** The plan has directory provisioning; `null` when Billing cannot answer. */
  readonly planIncluded: boolean | null;
  readonly hasVerifiedDomain: boolean;
  readonly lastSyncAt: string | null;
  readonly defaultWorkspaceIds: readonly string[];
  readonly defaultWorkspaceRole: ScimWorkspaceRole;
  readonly workspaces: readonly {
    readonly id: string;
    readonly name: string;
  }[];
  readonly recentFailures: readonly {
    readonly at: string;
    readonly message: string;
  }[];
  /** The address the directory is configured with. */
  readonly baseUrl: string;
}

export interface ScimToken {
  readonly token: string;
  readonly baseUrl: string;
}

const malformed = (what: string): never => {
  throw new Error(`scim.malformed: ${what}`);
};

const record = (wire: unknown): Record<string, unknown> =>
  typeof wire === "object" && wire !== null && !Array.isArray(wire)
    ? (wire as Record<string, unknown>)
    : malformed("object");

const text = (value: unknown, what: string): string =>
  typeof value === "string" ? value : malformed(what);

const list = (value: unknown, what: string): unknown[] =>
  Array.isArray(value) ? value : malformed(what);

export function parseScimSettings(wire: unknown): ScimSettings {
  const row = record(wire);
  return {
    on: typeof row.on === "boolean" ? row.on : malformed("on"),
    planIncluded:
      typeof row.planIncluded === "boolean" ? row.planIncluded : null,
    hasVerifiedDomain: row.hasVerifiedDomain === true,
    lastSyncAt: typeof row.lastSyncAt === "string" ? row.lastSyncAt : null,
    defaultWorkspaceIds: list(row.defaultWorkspaceIds, "workspaceIds").map(
      (id) => text(id, "workspaceId"),
    ),
    defaultWorkspaceRole:
      row.defaultWorkspaceRole === "Viewer" ? "Viewer" : "Member",
    workspaces: list(row.workspaces, "workspaces").map((entry) => {
      const workspace = record(entry);
      return {
        id: text(workspace.id, "workspace.id"),
        name: text(workspace.name, "workspace.name"),
      };
    }),
    recentFailures: list(row.recentFailures, "failures").map((entry) => {
      const failure = record(entry);
      return {
        at: text(failure.at, "failure.at"),
        message: text(failure.message, "failure.message"),
      };
    }),
    baseUrl: text(row.baseUrl, "baseUrl"),
  };
}

export function parseScimToken(wire: unknown): ScimToken {
  const row = record(wire);
  return {
    token: text(row.token, "token"),
    baseUrl: text(row.baseUrl, "baseUrl"),
  };
}

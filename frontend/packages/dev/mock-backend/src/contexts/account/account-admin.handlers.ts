// One Account per member, owned while `auth.accountOwner` holds. Custom roles start from a seed; each
// store keeps its own copy, so a create or a change lives as long as that store.
import { defineMockOperation } from "../../operations/types";
import { noContent, ok } from "../../transport/create-response";
import type { MockStore } from "../../state/mock-store";

const FORBIDDEN = {
  status: 403,
  body: {
    title: "Forbidden",
    status: 403,
    detail: "Only an Account Owner or Admin can see this.",
  },
};

const ROLES = [
  {
    name: "Kiểm toán nội bộ",
    description:
      "Đọc mọi thứ ở board mở, xem nhật ký kiểm toán, không sửa dữ liệu.",
    baseRole: "Member",
    status: "Active",
    addedActions: ["ReadAudit", "ViewBilling"],
    removedActions: [
      "CreateBoard",
      "CreatePage",
      "CreateItem",
      "UpdateItem",
      "MoveItem",
      "AssignItem",
      "UpdatePage",
      "ChatMessagePost",
    ],
    memberCount: 3,
  },
  {
    name: "Điều phối nhân sự",
    description: "Mời người, sửa hồ sơ thành viên trong workspace.",
    baseRole: "Member",
    status: "Active",
    addedActions: ["InviteMember", "ManageMemberProfile"],
    removedActions: [],
    memberCount: 2,
  },
  {
    name: "Quản lý tích hợp",
    description: "Kết nối dịch vụ ngoài và soạn quy tắc tự động hoá.",
    baseRole: "Member",
    status: "Active",
    addedActions: ["ManageIntegrations", "ManageAutomation"],
    removedActions: [],
    memberCount: 2,
  },
  {
    name: "Khách đối tác",
    description: "Khách chỉ xem và bình luận ở board được chia sẻ.",
    baseRole: "Guest",
    status: "Active",
    addedActions: [],
    removedActions: ["ChatMessagePost", "ChatMessageReact", "ChatSearch"],
    memberCount: 1,
  },
  {
    name: "Trưởng nhóm dự án",
    description: "Quản lý nhóm cho dự án ngắn hạn.",
    baseRole: "Member",
    status: "Archived",
    addedActions: ["ManageTeams"],
    removedActions: [],
    memberCount: 0,
  },
] as const;

const A = "allow";
const D = "deny";
const L = "level";
type Cell = typeof A | typeof D | typeof L;

// Mirrors the server's WorkspaceRoleBaseline and PermissionCatalog: [action, area, owner, admin, member, guest].
const CATALOG: readonly (readonly [string, string, Cell, Cell, Cell, Cell])[] =
  [
    ["CreateWorkspace", "account", A, D, D, D],
    ["ManageAccount", "account", A, D, D, D],
    ["ManageAccountSecurity", "account", A, D, D, D],
    ["ManageDashboards", "analytics", A, A, D, D],
    ["ReadAudit", "audit", A, A, D, D],
    ["ManageAutomation", "automation", A, A, D, D],
    ["ViewBilling", "billing", A, D, D, D],
    ["AssignItem", "boards", A, L, L, L],
    ["CreateBoard", "boards", A, A, A, D],
    ["CreateBoardView", "boards", A, L, L, L],
    ["CreateField", "boards", A, L, L, L],
    ["CreateItem", "boards", A, L, L, L],
    ["DeleteField", "boards", A, L, L, L],
    ["ManageBoard", "boards", A, L, L, L],
    ["ManageBoardPermission", "boards", A, L, L, L],
    ["MoveItem", "boards", A, L, L, L],
    ["ShareBoardView", "boards", A, L, L, L],
    ["UpdateBoardView", "boards", A, L, L, L],
    ["UpdateField", "boards", A, L, L, L],
    ["UpdateItem", "boards", A, L, L, L],
    ["ViewBoard", "boards", A, L, L, L],
    ["ChatCallStart", "chat", A, A, A, D],
    ["ChatChannelCreate", "chat", A, A, A, D],
    ["ChatChannelManage", "chat", A, A, A, D],
    ["ChatGroupManage", "chat", A, A, D, D],
    ["ChatMemberInvite", "chat", A, A, A, D],
    ["ChatMentionBroadcast", "chat", A, A, D, D],
    ["ChatMessageModerate", "chat", A, A, D, D],
    ["ChatMessagePin", "chat", A, A, A, D],
    ["ChatMessagePost", "chat", A, A, A, A],
    ["ChatMessageReact", "chat", A, A, A, A],
    ["ChatSearch", "chat", A, A, A, A],
    ["CreateComment", "collaboration", A, L, L, L],
    ["ManageSpaces", "organization", A, A, D, D],
    ["ManageTeams", "organization", A, A, D, D],
    ["ArchivePage", "pages", A, L, L, L],
    ["CreatePage", "pages", A, A, A, D],
    ["DeletePage", "pages", A, L, L, L],
    ["ManagePagePermission", "pages", A, L, L, L],
    ["SharePage", "pages", A, L, L, L],
    ["UpdatePage", "pages", A, L, L, L],
    ["ViewPage", "pages", A, L, L, L],
    ["ChangeMemberRole", "people", A, D, D, D],
    ["InviteMember", "people", A, A, D, D],
    ["ManageMemberProfile", "people", A, A, D, D],
    ["RemoveMember", "people", A, A, D, D],
    ["ViewMembers", "people", A, A, A, D],
    ["ManageApiTokens", "security", A, D, D, D],
    ["ArchiveWorkspace", "workspace", A, D, D, D],
    ["DeleteWorkspace", "workspace", A, D, D, D],
    ["ManageIntegrations", "workspace", A, A, D, D],
    ["ManageWorkspace", "workspace", A, D, D, D],
    ["ManageWorkspaceSettings", "workspace", A, A, D, D],
    ["RestoreWorkspace", "workspace", A, D, D, D],
    ["ViewWorkspace", "workspace", A, A, A, A],
  ];
const OWNER_LOCKED = new Set([
  "CreateWorkspace",
  "ManageAccount",
  "ManageAccountSecurity",
  "ChangeMemberRole",
  "ManageApiTokens",
  "ManageWorkspace",
  "ArchiveWorkspace",
  "RestoreWorkspace",
  "DeleteWorkspace",
]);
const NOT_REMOVABLE = new Set(["ViewWorkspace", "ViewBoard", "ViewPage"]);

function catalogEntry([
  action,
  area,
  owner,
  admin,
  member,
  guest,
]: (typeof CATALOG)[number]) {
  const level =
    area === "account" ? "account" : member === L ? "resource" : "workspace";
  const locked = OWNER_LOCKED.has(action);
  return {
    action,
    area,
    labelKey: `governance.permission.${action.charAt(0).toLowerCase()}${action.slice(1)}`,
    level,
    canAdd: level === "workspace" && !locked,
    canRemove: !locked && !NOT_REMOVABLE.has(action),
    locked,
    baseline: { owner, admin, member, guest },
  };
}

interface RoleRow {
  id: string;
  name: string;
  description: string | null;
  baseRole: string;
  status: string;
  addedActions: string[];
  removedActions: string[];
  version: number;
  memberCount: number;
}

const ROLE_ROWS = new WeakMap<MockStore, RoleRow[]>();

function rolesOf(store: MockStore): RoleRow[] {
  let rows = ROLE_ROWS.get(store);
  if (!rows) {
    rows = ROLES.map((role, index) => ({
      id: `role-${index + 1}`,
      ...role,
      addedActions: [...role.addedActions],
      removedActions: [...role.removedActions],
      version: 1,
    }));
    ROLE_ROWS.set(store, rows);
  }
  return rows;
}

const ROLE_NAME_MAX = 60;
const BASES = ["Admin", "Member", "Guest"];

function problem(
  status: number,
  detail: string,
  codes: { errorCode?: string; ruleCode?: string },
) {
  return {
    status,
    body: { title: detail, status, detail, ...codes },
  };
}

const ruleRefusal = (ruleCode: string, detail: string) =>
  problem(422, detail, { errorCode: "business_rule", ruleCode });

/** The same checks the server makes, in the same order, against the catalog above. */
function refuseRole(
  rows: RoleRow[],
  self: string | null,
  input: {
    name?: string | null;
    baseRole: string;
    addedActions?: string[] | null;
    removedActions?: string[] | null;
  },
) {
  const name = (input.name ?? "").trim();
  if (!name)
    return ruleRefusal("Governance_Role_NameRequired", "A role needs a name.");
  if (name.length > ROLE_NAME_MAX)
    return ruleRefusal(
      "Governance_Role_NameTooLong",
      "A role name has at most 60 characters.",
    );
  if (!BASES.includes(input.baseRole))
    return ruleRefusal(
      "Governance_Role_BaseInvalid",
      "A role is based on Admin, Member or Guest.",
    );
  const key = input.baseRole.toLowerCase() as "admin" | "member" | "guest";
  const entries = new Map(CATALOG.map((row) => [row[0], catalogEntry(row)]));
  for (const action of input.addedActions ?? []) {
    const entry = entries.get(action);
    if (!entry)
      return ruleRefusal(
        "Governance_Role_ActionUnknown",
        `'${action}' is not in the catalog.`,
      );
    if (entry.locked)
      return ruleRefusal(
        "Governance_Role_ActionLocked",
        `'${action}' stays with the Owner.`,
      );
    if (key === "guest")
      return ruleRefusal(
        "Governance_Role_GuestCannotAdd",
        "A Guest-based role cannot add actions.",
      );
    if (!entry.canAdd)
      return ruleRefusal(
        "Governance_Role_ActionNotAddable",
        `'${action}' can only be removed.`,
      );
    if (entry.baseline[key] !== D)
      return ruleRefusal(
        "Governance_Role_ActionInBase",
        `The base already holds '${action}'.`,
      );
  }
  for (const action of input.removedActions ?? []) {
    const entry = entries.get(action);
    if (!entry)
      return ruleRefusal(
        "Governance_Role_ActionUnknown",
        `'${action}' is not in the catalog.`,
      );
    if (entry.locked || !entry.canRemove)
      return ruleRefusal(
        "Governance_Role_ActionNotRemovable",
        `'${action}' cannot be removed.`,
      );
    if (entry.baseline[key] === D)
      return ruleRefusal(
        "Governance_Role_ActionNotInBase",
        `The base does not hold '${action}'.`,
      );
  }
  if (
    (input.addedActions ?? []).length + (input.removedActions ?? []).length ===
    0
  )
    return ruleRefusal(
      "Governance_Role_NoChanges",
      "A role must add or remove at least one action.",
    );
  const taken = rows.some(
    (row) =>
      row.id !== self && row.name.trim().toLowerCase() === name.toLowerCase(),
  );
  if (taken)
    return problem(409, "A role with this name already exists.", {
      errorCode: "governance.role.name_taken",
    });
  return null;
}

// Who holds which custom role, per workspace. Seeded once from the members in a fixed order so each
// role starts with up to two holders; assign and remove change it for the life of the store.
const WORKSPACE_HOLDERS = new WeakMap<
  MockStore,
  Map<string, Map<string, string>>
>();

function holdersOf(store: MockStore, workspaceId: string): Map<string, string> {
  let byWorkspace = WORKSPACE_HOLDERS.get(store);
  if (!byWorkspace) {
    byWorkspace = new Map();
    WORKSPACE_HOLDERS.set(store, byWorkspace);
  }
  let holders = byWorkspace.get(workspaceId);
  if (!holders) {
    holders = new Map();
    const members = store.getWorkspaceMembers(workspaceId);
    rolesOf(store).forEach((role, index) => {
      if (role.status !== "Active" || role.memberCount === 0) return;
      // A role is seeded on people who already hold its base, so the seed changes nobody's kind.
      const pool = members.filter(
        (m) => m.role === role.baseRole.toLowerCase(),
      );
      const wanted = Math.min(role.memberCount, 2);
      let given = 0;
      for (let i = 0; i < pool.length && given < wanted; i += 1) {
        const member = pool[(index * 2 + i) % pool.length];
        if (!member || holders?.has(member.userId)) continue;
        holders?.set(member.userId, role.id);
        given += 1;
      }
    });
    byWorkspace.set(workspaceId, holders);
  }
  return holders;
}

/** The server gives custom roles on the Enterprise plan only. */
function customRolesEnabled(store: MockStore): boolean {
  return store.billing.planCode === "enterprise";
}

function accountWorkspaces(store: MockStore) {
  return store
    .getWorkspaces()
    .filter(
      (workspace) =>
        !workspace.isPersonal &&
        store.isCurrentMemberOf(workspace.id) &&
        !store.isWorkspaceDeleted(workspace.id),
    );
}

function currentAccount(store: MockStore) {
  const user = store.getCurrentUser();
  const workspaces = accountWorkspaces(store);
  // The mock directory lists a few members per workspace but counts the seeded headcount, so the
  // Account counts people as the sum of its workspaces' headcounts.
  const people = workspaces.reduce(
    (sum, workspace) => sum + store.getWorkspaceMemberCount(workspace.id),
    0,
  );
  return {
    id: `account-${user.id}`,
    name: workspaces[0]?.name ?? user.name,
    myRole: store.auth.accountOwner ? "Owner" : null,
    people,
  };
}

function canAdminister(store: MockStore): boolean {
  return store.auth.accountOwner;
}

const ACCOUNT_CHANGES = [
  {
    id: "chg-6",
    kind: "SsoRequirementChanged",
    summary: "On",
    at: "2026-11-28T02:14:00Z",
  },
  {
    id: "chg-5",
    kind: "SsoDomainVerified",
    summary: "minhan.vn",
    at: "2026-11-28T01:52:00Z",
  },
  {
    id: "chg-4",
    kind: "SsoProviderSaved",
    summary: "Microsoft Entra · https://login.microsoftonline.com/minhan/v2.0",
    at: "2026-11-27T03:05:00Z",
  },
  {
    id: "chg-3",
    kind: "AccountRenamed",
    summary: "Minh An Group → Tập đoàn Minh An",
    at: "2026-11-26T08:31:00Z",
  },
  {
    id: "chg-2",
    kind: "MfaRequirementChanged",
    summary: "On",
    at: "2026-11-22T01:55:00Z",
  },
  {
    id: "chg-1",
    kind: "SsoDomainAdded",
    summary: "minhan.com.vn",
    at: "2026-11-20T07:18:00Z",
    left: true,
  },
] as const;

/** `from`, `before` and `limit` as the server reads them, over rows newest first. */
function pageOf<T extends { at: string }>(
  rows: readonly T[],
  query: URLSearchParams,
) {
  const from = query.get("from");
  const before = query.get("before");
  const limit = Math.min(
    Math.max(Number(query.get("limit") ?? 20) || 20, 1),
    50,
  );
  const kept = rows.filter(
    (row) =>
      (!from || Date.parse(row.at) >= Date.parse(from)) &&
      (!before || Date.parse(row.at) < Date.parse(before)),
  );
  return { items: kept.slice(0, limit), hasMore: kept.length > limit };
}

export const accountAdminOperations = [
  defineMockOperation<Record<string, never>, never, unknown>({
    id: "account.current.get",
    contract: { kind: "openapi", operationId: "Accounts.GetCurrentAccount" },
    method: "GET",
    route: "/accounts/current",
    async handle({ store }) {
      const account = currentAccount(store);
      return ok({
        id: account.id,
        name: account.name,
        slug: null,
        legalName: null,
        type: "Organization",
        status: "Active",
        defaultRegionCode: "VN",
        myRole: account.myRole,
        version: 1,
        people: account.people,
      });
    },
  }),

  defineMockOperation<{ accountId: string }, never, unknown>({
    id: "account.accountWorkspaces.list",
    contract: {
      kind: "openapi",
      operationId: "Workspaces.Workspaces.GetAccountWorkspaces",
    },
    method: "GET",
    route: "/accounts/:accountId/workspaces",
    async handle({ store }) {
      if (!canAdminister(store)) return FORBIDDEN;
      return ok(
        accountWorkspaces(store).map((workspace) => ({
          id: workspace.id,
          name: workspace.name,
          slug: workspace.slug,
          memberCount: store.getWorkspaceMemberCount(workspace.id),
          isArchived: store.isWorkspaceArchived(workspace.id),
        })),
      );
    },
  }),

  defineMockOperation<Record<string, never>, never, unknown>({
    id: "account.roles.list",
    contract: { kind: "openapi", operationId: "Governance.Roles.List" },
    method: "GET",
    route: "/accounts/roles",
    async handle({ store }) {
      if (!canAdminister(store)) return FORBIDDEN;
      return ok({ roles: rolesOf(store) });
    },
  }),

  defineMockOperation<
    Record<string, never>,
    {
      name?: string | null;
      description?: string | null;
      baseRole?: string | null;
      addedActions?: string[] | null;
      removedActions?: string[] | null;
    },
    unknown
  >({
    id: "account.roles.create",
    contract: { kind: "openapi", operationId: "Governance.Roles.Create" },
    method: "POST",
    route: "/accounts/roles",
    async handle({ store, body }) {
      if (!canAdminister(store)) return FORBIDDEN;
      const rows = rolesOf(store);
      const input = { ...body, baseRole: (body?.baseRole ?? "").trim() };
      const refused = refuseRole(rows, null, input);
      if (refused) return refused;
      const row: RoleRow = {
        id: `role-${rows.length + 1}`,
        name: (body?.name ?? "").trim(),
        description: body?.description?.trim() || null,
        baseRole: input.baseRole,
        status: "Active",
        addedActions: [...(body?.addedActions ?? [])],
        removedActions: [...(body?.removedActions ?? [])],
        version: 1,
        memberCount: 0,
      };
      rows.push(row);
      return ok(row, 201);
    },
  }),

  defineMockOperation<
    { roleId: string },
    {
      expectedVersion?: number;
      name?: string | null;
      description?: string | null;
      addedActions?: string[] | null;
      removedActions?: string[] | null;
    },
    unknown
  >({
    id: "account.roles.update",
    contract: { kind: "openapi", operationId: "Governance.Roles.Update" },
    method: "PATCH",
    route: "/accounts/roles/:roleId",
    async handle({ store, body, params }) {
      if (!canAdminister(store)) return FORBIDDEN;
      const rows = rolesOf(store);
      const row = rows.find((r) => r.id === params.roleId);
      if (!row) return problem(404, "The role was not found.", {});
      if (row.status === "Archived")
        return ruleRefusal(
          "Governance_Role_Archived",
          "An archived role cannot change.",
        );
      if (body?.expectedVersion !== row.version)
        return problem(412, "The role changed since it was read.", {
          errorCode: "concurrency.version_mismatch",
        });
      const refused = refuseRole(rows, row.id, {
        ...body,
        baseRole: row.baseRole,
      });
      if (refused) return refused;
      row.name = (body?.name ?? "").trim();
      row.description = body?.description?.trim() || null;
      row.addedActions = [...(body?.addedActions ?? [])];
      row.removedActions = [...(body?.removedActions ?? [])];
      row.version += 1;
      return ok(row);
    },
  }),

  defineMockOperation<
    { roleId: string },
    {
      expectedVersion?: number;
      moveToRoleId?: string | null;
      moveToBase?: boolean;
    },
    unknown
  >({
    id: "account.roles.archive",
    contract: { kind: "openapi", operationId: "Governance.Roles.Archive" },
    method: "POST",
    route: "/accounts/roles/:roleId/archive",
    async handle({ store, body, params }) {
      if (!canAdminister(store)) return FORBIDDEN;
      const rows = rolesOf(store);
      const row = rows.find((r) => r.id === params.roleId);
      if (!row) return problem(404, "The role was not found.", {});
      if (row.status === "Archived") return ok({ ...row, memberCount: 0 });
      if (body?.expectedVersion !== row.version)
        return problem(412, "The role changed since it was read.", {
          errorCode: "concurrency.version_mismatch",
        });
      const moveToBase = body?.moveToBase === true;
      const targetId = body?.moveToRoleId ?? null;
      if (moveToBase && targetId)
        return ruleRefusal(
          "Governance_Role_ArchiveTargetInvalid",
          "Move people to one role or back to their built-in role, not both.",
        );
      if (row.memberCount > 0 && !moveToBase) {
        if (!targetId)
          return ruleRefusal(
            "Governance_Role_ArchiveNeedsTarget",
            "People hold this role; choose the role they move to.",
          );
        const target = rows.find((r) => r.id === targetId);
        const rank = (base: string) =>
          base === "Guest" ? 1 : base === "Member" ? 2 : 3;
        if (
          !target ||
          target.id === row.id ||
          target.status !== "Active" ||
          rank(target.baseRole) > rank(row.baseRole)
        )
          return ruleRefusal(
            "Governance_Role_ArchiveTargetInvalid",
            "People can only move to another active role that is not above this one.",
          );
        target.memberCount += row.memberCount;
      }
      row.memberCount = 0;
      row.status = "Archived";
      row.version += 1;
      return ok(row);
    },
  }),

  defineMockOperation<{ roleId: string }, never, unknown>({
    id: "account.roles.usage",
    contract: { kind: "openapi", operationId: "Governance.Roles.Usage" },
    method: "GET",
    route: "/accounts/roles/:roleId/usage",
    async handle({ store, params }) {
      if (!canAdminister(store)) return FORBIDDEN;
      const rows = rolesOf(store);
      const index = rows.findIndex((r) => r.id === params.roleId);
      const row = rows[index];
      if (!row) return problem(404, "The role was not found.", {});
      // Holders are drawn from the workspace members in a fixed order, offset per role so roles differ.
      const pools = accountWorkspaces(store).map((workspace) => ({
        workspaceId: workspace.id,
        members: store
          .getWorkspaceMembers(workspace.id)
          .filter((m) => m.role !== "owner"),
      }));
      const byWorkspace = new Map<
        string,
        { userId: string; name: string | null }[]
      >();
      let taken = 0;
      for (let round = 0; taken < row.memberCount && round < 50; round += 1) {
        let progressed = false;
        for (const pool of pools) {
          if (taken >= row.memberCount) break;
          const member =
            pool.members[(index + round) % Math.max(pool.members.length, 1)];
          if (!member || round >= pool.members.length) continue;
          const list = byWorkspace.get(pool.workspaceId) ?? [];
          if (list.some((h) => h.userId === member.userId)) continue;
          list.push({
            userId: member.userId,
            name: store.getUser(member.userId)?.name ?? null,
          });
          byWorkspace.set(pool.workspaceId, list);
          taken += 1;
          progressed = true;
        }
        if (!progressed && round > 0) break;
      }
      return ok({
        roleId: row.id,
        workspaces: [...byWorkspace].map(([workspaceId, holders]) => ({
          workspaceId,
          holders,
        })),
      });
    },
  }),

  defineMockOperation<{ workspaceId: string }, never, unknown>({
    id: "governance.access.explain",
    contract: { kind: "openapi", operationId: "Governance.Access.Explain" },
    method: "GET",
    route: "/workspaces/:workspaceId/access-explanations",
    async handle({ store, params, request }) {
      const userId = request.searchParams.get("userId") ?? "";
      const action = request.searchParams.get("action") ?? "";
      const resourceKind = request.searchParams.get("resourceKind");
      const resourceId = request.searchParams.get("resourceId");
      const member = store
        .getWorkspaceMembers(params.workspaceId)
        .find((m) => m.userId === userId);
      if (!member)
        return {
          status: 404,
          body: { title: "Not Found", status: 404, detail: "No such member." },
        };
      const stored = (member.role.charAt(0).toUpperCase() +
        member.role.slice(1)) as "Owner" | "Admin" | "Member" | "Guest";
      const roleId = holdersOf(store, params.workspaceId).get(userId);
      const custom = roleId
        ? rolesOf(store).find((r) => r.id === roleId)
        : undefined;
      const effective = custom ? (custom.baseRole as typeof stored) : stored;
      const steps: {
        order: number;
        code: string;
        outcome: string;
        detail: string;
      }[] = [];
      const sources: string[] = [];
      const step = (code: string, outcome: string, detail: string) =>
        steps.push({ order: steps.length + 1, code, outcome, detail });
      step(
        "membership",
        "applies",
        `Active member with the built-in role ${stored}.`,
      );
      let allowed: boolean;
      if (stored === "Owner") {
        sources.push("workspace-owner");
        step(
          "owner",
          "allows",
          "A workspace Owner passes every check except an unreachable resource.",
        );
        allowed = true;
      } else {
        if (custom) {
          sources.push("custom-role");
          step(
            "custom-role",
            "applies",
            `Custom role '${custom.name}' replaces the built-in role.`,
          );
        }
        // The mock's baseline: Admin holds every action, a Member all but the Manage ones, a Guest only views.
        const base =
          effective === "Admin" ||
          (effective === "Member" && !action.startsWith("Manage")) ||
          (effective === "Guest" && action.startsWith("View"));
        if (base) sources.push("role-baseline");
        step(
          "baseline",
          base ? "allows" : "denies",
          `The ${effective} baseline for ${action}.`,
        );
        allowed = base;
        if (custom?.removedActions.includes(action)) {
          step("role-removes", "denies", `The custom role removes ${action}.`);
          allowed = false;
        } else if (custom?.addedActions.includes(action)) {
          step("role-adds", "allows", `The custom role adds ${action}.`);
          allowed = true;
        }
        if (resourceKind && resourceId) {
          const boardRole = store
            .getBoardMembers(resourceId)
            .find((m) => m.userId === userId)?.role;
          if (boardRole) {
            sources.push("board-membership");
            step(
              "board-membership",
              "allows",
              `Board member with the role ${boardRole}.`,
            );
          }
        }
      }
      step(
        "result",
        allowed ? "allows" : "denies",
        allowed ? "Allowed." : "Not allowed (Denied).",
      );
      return ok({
        userId,
        action,
        resourceKind,
        resourceId,
        allowed,
        decision: allowed ? "Allowed" : "Denied",
        storedRole: stored,
        effectiveRole: effective,
        customRoleName: custom?.name ?? null,
        sources,
        steps,
      });
    },
  }),

  defineMockOperation<{ workspaceId: string }, never, unknown>({
    id: "governance.roles.list-for-workspace",
    contract: {
      kind: "openapi",
      operationId: "Governance.Roles.ListForWorkspace",
    },
    method: "GET",
    route: "/workspaces/:workspaceId/roles",
    async handle({ store, params }) {
      const holders = holdersOf(store, params.workspaceId);
      const builtIn = ["Owner", "Admin", "Member", "Guest"].map((name) => ({
        kind: "BuiltIn",
        id: null,
        key: name,
        name,
        description: null,
        baseRole: name,
        status: "Active",
        addedActions: [],
        removedActions: [],
        memberCount: 0,
        holderUserIds: [],
      }));
      const custom = rolesOf(store).map((row) => {
        const holderUserIds = [...holders]
          .filter(([, roleId]) => roleId === row.id)
          .map(([userId]) => userId);
        return {
          kind: "Custom",
          id: row.id,
          key: row.id,
          name: row.name,
          description: row.description,
          baseRole: row.baseRole,
          status: row.status,
          addedActions: row.addedActions,
          removedActions: row.removedActions,
          memberCount: holderUserIds.length,
          holderUserIds,
        };
      });
      return ok({
        roles: [...builtIn, ...custom],
        customRolesEnabled: customRolesEnabled(store),
      });
    },
  }),

  defineMockOperation<
    { workspaceId: string; userId: string },
    { roleId?: string | null },
    unknown
  >({
    id: "governance.roles.assign",
    contract: { kind: "openapi", operationId: "Governance.Roles.Assign" },
    method: "PUT",
    route: "/workspaces/:workspaceId/members/:userId/custom-role",
    async handle({ store, params, body }) {
      if (!customRolesEnabled(store))
        return problem(403, "Custom roles are part of the Enterprise plan.", {
          errorCode: "plan.feature_not_enabled",
        });
      const role = rolesOf(store).find((r) => r.id === body?.roleId);
      if (!role) return problem(404, "The role was not found.", {});
      if (role.status !== "Active")
        return ruleRefusal(
          "Governance_Role_Archived",
          "An archived role cannot be assigned.",
        );
      const member = store
        .getWorkspaceMembers(params.workspaceId)
        .find((m) => m.userId === params.userId);
      if (!member) return problem(404, "The member was not found.", {});
      if (member.role === "owner")
        return ruleRefusal(
          "Governance_Role_OwnerCannotHoldRole",
          "A workspace Owner keeps the Owner role.",
        );
      holdersOf(store, params.workspaceId).set(params.userId, role.id);
      return noContent();
    },
  }),

  defineMockOperation<{ workspaceId: string; userId: string }, never, unknown>({
    id: "governance.roles.remove",
    contract: { kind: "openapi", operationId: "Governance.Roles.Remove" },
    method: "DELETE",
    route: "/workspaces/:workspaceId/members/:userId/custom-role",
    async handle({ store, params }) {
      holdersOf(store, params.workspaceId).delete(params.userId);
      return noContent();
    },
  }),

  defineMockOperation<Record<string, never>, never, unknown>({
    id: "account.permissions.catalog",
    contract: {
      kind: "openapi",
      operationId: "Governance.Permissions.Catalog",
    },
    method: "GET",
    route: "/permissions/catalog",
    async handle() {
      return ok({ actions: CATALOG.map(catalogEntry) });
    },
  }),

  defineMockOperation<Record<string, never>, never, unknown>({
    id: "account.roles.activity",
    contract: { kind: "openapi", operationId: "Governance.Roles.Activity" },
    method: "GET",
    route: "/accounts/roles/activity",
    async handle({ store, request }) {
      if (!canAdminister(store)) return FORBIDDEN;
      const user = store.getCurrentUser();
      const workspace = accountWorkspaces(store)[0];
      const subject = workspace
        ? store
            .getWorkspaceMembers(workspace.id)
            .find((member) => member.userId !== user.id)
        : undefined;
      const entry = (
        id: string,
        kind: string,
        role: number,
        occurredAt: string,
        withSubject = false,
      ) => ({
        id,
        kind,
        actorUserId: user.id,
        actorName: user.name,
        roleId: `role-${role + 1}`,
        roleName: ROLES[role]?.name ?? "",
        workspaceId: withSubject ? (workspace?.id ?? null) : null,
        subjectUserId: withSubject ? (subject?.userId ?? null) : null,
        subjectName:
          withSubject && subject
            ? (store.getUser(subject.userId)?.name ?? null)
            : null,
        occurredAt,
      });
      const rows = [
        entry("act-4", "Created", 3, "2026-11-28T02:14:00Z"),
        entry("act-3", "Assigned", 0, "2026-11-27T08:30:00Z", true),
        entry("act-2", "Archived", 4, "2026-11-25T03:05:00Z"),
        entry("act-1", "Updated", 1, "2026-11-24T09:40:00Z"),
      ].map((row) => ({ ...row, at: row.occurredAt }));
      const page = pageOf(rows, request.searchParams);
      return ok({
        items: page.items.map(({ at: _at, ...row }) => row),
        hasMore: page.hasMore,
      });
    },
  }),

  defineMockOperation<Record<string, never>, never, unknown>({
    id: "account.audit.list",
    contract: { kind: "openapi", operationId: "Accounts.Audit.List" },
    method: "GET",
    route: "/accounts/audit",
    async handle({ store, request }) {
      if (!canAdminister(store)) return FORBIDDEN;
      const user = store.getCurrentUser();
      const kinds = request.searchParams.getAll("kind");
      const rows = ACCOUNT_CHANGES.filter(
        (row) => kinds.length === 0 || kinds.includes(row.kind),
      );
      const page = pageOf(rows, request.searchParams);
      return ok({
        items: page.items.map((row) => ({
          id: row.id,
          kind: row.kind,
          actorUserId: "left" in row ? null : user.id,
          actorName: "left" in row ? null : user.name,
          summary: row.summary,
          occurredAt: row.at,
        })),
        hasMore: page.hasMore,
      });
    },
  }),
];

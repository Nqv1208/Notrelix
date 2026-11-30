// One Account per member, owned while `auth.accountOwner` holds. Custom roles and their changes are a
// fixed seed: the mock has no role editor yet.
import { defineMockOperation } from "../../operations/types";
import { ok } from "../../transport/create-response";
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
  { name: "Trưởng nhóm dự án", status: "Active" },
  { name: "Kế toán viên", status: "Active" },
  { name: "Kiểm duyệt nội dung", status: "Active" },
  { name: "Đối tác ngoài", status: "Active" },
  { name: "Thực tập sinh", status: "Archived" },
] as const;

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
      return ok({
        roles: ROLES.map((role, index) => ({
          id: `role-${index + 1}`,
          name: role.name,
          description: null,
          baseRole: "Member",
          status: role.status,
          addedActions: ["audit.read"],
          removedActions: [],
          version: 1,
        })),
      });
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

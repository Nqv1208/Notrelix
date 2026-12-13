/**
 * Account administration in the mock world, with the rules the server has: every write quotes the `version`
 * it read (412 when stale), Owner-only areas refuse everyone else (403), a Closed Account refuses every write
 * but the reopen (403 `account.suspended`), the last Owner cannot go, an invitation token is returned once.
 *
 *   GET  /accounts                                  the Accounts the person is an active member of (cursor, limit)
 *   GET  /accounts/current                          name, status, version, myRole
 *   PUT  /accounts/rename, PUT /accounts/legal-name
 *   GET  /accounts/members, PUT .../:id/role, PUT .../:id/status, POST .../:id/transfer-ownership
 *   GET  /accounts/invitations, POST (token once), POST .../:id/revoke, POST /accounts/invitations/accept
 *   GET  /accounts/lifecycle, POST .../close, POST .../reopen   (step-up proof "ManageAccountLifecycle")
 *   GET/PUT /accounts/region, GET/POST /accounts/routes, POST /accounts/routes/:id/change
 *   PUT  /accounts/security-policy/sso/domains/:id/auto-join
 */
import { defineMockOperation } from "../../operations/types";
import {
  created,
  noContent,
  notFound,
  ok,
} from "../../transport/create-response";
import type { MockStore } from "../../state/mock-store";
import { identityProblem } from "../identity/auth-flow.handlers";
import { accountWorkspaces, currentAccount } from "./account-admin.handlers";
import { spendStepUpProof } from "./account-security.handlers";

const ROLES = ["Owner", "Admin", "Member", "BillingAdmin", "SecurityAdmin"];
const REGIONS = [
  { code: "VN", name: "Vietnam" },
  { code: "SG", name: "Singapore" },
  { code: "DE", name: "Germany" },
  { code: "US", name: "United States" },
];
export const REOPEN_WINDOW_DAYS = 30;
const DAY = 86_400_000;

interface MemberRow {
  id: string;
  userId: string;
  name: string;
  email: string;
  role: string;
  status: "Active" | "Suspended";
  version: number;
}
interface InvitationRow {
  id: string;
  email: string;
  role: string;
  status: "Pending" | "Accepted" | "Revoked";
  expiresAt: string;
  createdAt: string;
  version: number;
  token: string;
}
interface RouteRow {
  id: string;
  slug: string;
  workspaceId: string | null;
  isDefault: boolean;
  version: number;
}
export interface AdministrationState {
  name: string;
  slug: string;
  legalName: string | null;
  version: number;
  status: "Active" | "Suspended" | "Closed";
  closedAt: string | null;
  members: MemberRow[];
  invitations: InvitationRow[];
  region: { code: string | null; version: number };
  routes: RouteRow[];
  sequence: number;
}

const STATES = new WeakMap<MockStore, AdministrationState>();

function stateOf(store: MockStore): AdministrationState {
  let state = STATES.get(store);
  if (state) return state;
  const user = store.getCurrentUser();
  const workspaces = accountWorkspaces(store);
  const first = workspaces[0];
  const others = (first ? store.getWorkspaceMembers(first.id) : [])
    .filter((m) => m.userId !== user.id && m.role !== "guest")
    .slice(0, 3);
  state = {
    name: currentAccount(store).name,
    slug: first?.slug ?? "account",
    legalName: null,
    version: 1,
    status: first ? store.accountStatusOf(first.id) : "Active",
    closedAt:
      first && store.accountStatusOf(first.id) === "Closed"
        ? store.getClock().isoNow()
        : null,
    members: [
      {
        id: `am-${user.id}`,
        userId: user.id,
        name: user.name,
        email: user.email,
        role: store.auth.accountOwner ? "Owner" : "Member",
        status: "Active",
        version: 1,
      },
      ...others.map((m, index) => {
        const person = store.getUser(m.userId);
        return {
          id: `am-${m.userId}`,
          userId: m.userId,
          name: person?.name ?? m.userId,
          email: person?.email ?? `${m.userId}@example.com`,
          role: index === 0 ? "Admin" : "Member",
          status: "Active" as const,
          version: 1,
        };
      }),
    ],
    invitations: [],
    region: { code: "VN", version: 1 },
    routes: first
      ? [
          {
            id: "route-1",
            slug: first.slug,
            workspaceId: first.id,
            isDefault: true,
            version: 1,
          },
        ]
      : [],
    sequence: 1,
  };
  STATES.set(store, state);
  return state;
}

const slugOf = (name: string) =>
  name
    .toLowerCase()
    .normalize("NFD")
    .replace(/[\u0300-\u036f]/g, "")
    .replace(/đ/g, "d")
    .replace(/[^a-z0-9]+/g, "-")
    .replace(/^-|-$/g, "");

interface MyAccountRow {
  id: string;
  name: string;
  slug: string;
  type: string;
  status: string;
  myRole: string;
}

/** The Accounts the person created in this mock world, and the replies kept for each Idempotency-Key. */
const CREATED = new WeakMap<
  MockStore,
  {
    accounts: MyAccountRow[];
    replies: Map<string, { fingerprint: string; row: MyAccountRow }>;
  }
>();
function createdOf(store: MockStore) {
  let state = CREATED.get(store);
  if (!state) {
    state = { accounts: [], replies: new Map() };
    CREATED.set(store, state);
  }
  return state;
}
/** Addresses other people already hold (the producer's unique index is global). */
const TAKEN_SLUGS = ["acme", "notrelix", "demo"];
const OWNED_ACCOUNT_LIMIT = 10;

const problem = (status: number, code: string, detail: string) =>
  identityProblem(status, code, detail);
const forbidden = (detail = "Not allowed.") =>
  problem(403, "forbidden", detail);
const stale = () =>
  problem(
    412,
    "common.precondition-failed",
    "The record changed since it was read.",
  );
const closedRefusal = () =>
  problem(
    403,
    "account.suspended",
    "The Account is closed. Changes are paused.",
  );
const ruleRefusal = (ruleCode: string, detail: string) => ({
  status: 422,
  body: {
    title: detail,
    status: 422,
    detail,
    errorCode: "business_rule",
    ruleCode,
  },
});

const isOwner = (store: MockStore) => store.auth.accountOwner;
/** Owner or Admin: the mock's caller is the Owner, or a plain member. */
const canAdminister = (store: MockStore) => store.auth.accountOwner;

/** Writes of a Closed or Suspended Account are refused except the reopen. */
const writesOpen = (state: AdministrationState) => state.status === "Active";

const ownersOf = (state: AdministrationState) =>
  state.members.filter((m) => m.role === "Owner" && m.status === "Active");

function memberWire(store: MockStore, row: MemberRow) {
  const { id, userId, name, email, role, status, version } = row;
  return {
    id,
    userId,
    name,
    email,
    role,
    status,
    version,
    isMe: userId === store.getCurrentUser().id,
  };
}
const invitationWire = ({ token: _token, ...row }: InvitationRow) => row;

function setWorkspaceStatus(store: MockStore, status: "Active" | "Closed") {
  for (const workspace of accountWorkspaces(store))
    store.setAccountStatus(workspace.id, status);
}

export const accountAdministrationOperations = [
  defineMockOperation({
    id: "account.list",
    contract: { kind: "openapi", operationId: "Accounts.ListMyAccounts" },
    method: "GET",
    route: "/accounts",
    async handle({ store, query }) {
      const limit =
        query.limit === undefined || query.limit === ""
          ? 50
          : Number(query.limit);
      const cursor =
        query.cursor === undefined || query.cursor === ""
          ? 0
          : Number(query.cursor);
      if (!Number.isInteger(limit) || limit < 1 || limit > 100)
        return problem(400, "common.validation", "The limit is 1 to 100.");
      if (!Number.isInteger(cursor) || cursor < 0)
        return problem(400, "common.validation", "The cursor is not valid.");
      // Only an active Account membership is listed: a person who reaches the Account through a workspace alone is not.
      const account = currentAccount(store);
      const own = account.myRole
        ? [
            {
              id: account.id,
              name: stateOf(store).name,
              slug: slugOf(stateOf(store).name),
              type: "Team",
              status: stateOf(store).status,
              myRole: account.myRole,
            },
          ]
        : [];
      const rows = [...own, ...createdOf(store).accounts].sort(
        (a, b) => a.name.localeCompare(b.name) || a.id.localeCompare(b.id),
      );
      const items = rows.slice(cursor, cursor + limit);
      return ok({
        items,
        nextCursor:
          cursor + items.length < rows.length
            ? String(cursor + items.length)
            : null,
      });
    },
  }),

  defineMockOperation<
    Record<string, never>,
    { name?: string; slug?: string | null; legalName?: string | null },
    unknown
  >({
    id: "account.create",
    contract: { kind: "openapi", operationId: "Accounts.CreateAccount" },
    method: "POST",
    route: "/accounts",
    async handle({ store, body, request }) {
      // The mock person always has a confirmed email, so the producer's 403 for an unconfirmed one is not reachable here.
      const key = request.headers.get("Idempotency-Key");
      if (key === null || key.length < 8 || key.length > 128)
        return problem(
          400,
          "common.validation",
          "Idempotency-Key is required (8 to 128 characters).",
        );
      const name = String(body?.name ?? "").trim();
      const chosen =
        typeof body?.slug === "string" && body.slug.trim() !== ""
          ? body.slug.trim()
          : null;
      if (name === "" || name.length > 160)
        return problem(
          400,
          "common.validation",
          "The name is 1 to 160 characters.",
        );
      if (
        chosen !== null &&
        !(
          chosen.length >= 3 &&
          chosen.length <= 63 &&
          /^[a-z0-9]+(-[a-z0-9]+)*$/.test(chosen)
        )
      )
        return problem(
          400,
          "common.validation",
          "The address is 3 to 63 lowercase letters, digits and single hyphens.",
        );
      if (typeof body?.legalName === "string" && body.legalName.length > 200)
        return problem(
          400,
          "common.validation",
          "The legal name is 200 characters at most.",
        );

      const mine = createdOf(store);
      const fingerprint = JSON.stringify([
        name,
        chosen,
        body?.legalName ?? null,
      ]);
      const replay = mine.replies.get(key);
      if (replay) {
        if (replay.fingerprint !== fingerprint)
          return problem(
            409,
            "idempotency.payload-mismatch",
            "The Idempotency-Key was used with a different payload.",
          );
        return created(replay.row);
      }

      const ownedHere =
        mine.accounts.length +
        (currentAccount(store).myRole === "Owner" ? 1 : 0);
      if (ownedHere >= OWNED_ACCOUNT_LIMIT)
        return problem(
          409,
          "accounts.account.limit-reached",
          "You own the most accounts a person may own.",
        );

      const held = new Set([
        ...TAKEN_SLUGS,
        slugOf(stateOf(store).name),
        ...mine.accounts.map((a) => a.slug),
      ]);
      let slug = chosen;
      if (slug === null) {
        const stem = slugOf(name).slice(0, 56).replace(/-$/, "");
        slug =
          stem.length >= 3 && !held.has(stem)
            ? stem
            : `${stem || "account"}-${mine.accounts.length + 1}x${name.length}`;
        while (held.has(slug)) slug += "x";
      } else if (held.has(slug)) {
        return problem(
          409,
          "accounts.account.slug-taken",
          "The address is already taken.",
        );
      }

      const row: MyAccountRow = {
        id: `account-${slug}`,
        name,
        slug,
        type: "Team",
        status: "Active",
        myRole: "Owner",
      };
      mine.accounts.push(row);
      mine.replies.set(key, { fingerprint, row });
      return created(row);
    },
  }),

  defineMockOperation({
    id: "account.current.get",
    contract: { kind: "openapi", operationId: "Accounts.GetCurrentAccount" },
    method: "GET",
    route: "/accounts/current",
    async handle({ store, request }) {
      const account = currentAccount(store);
      const state = stateOf(store);
      // The Account the caller names: only an Account they are a member of answers, any other is refused alike.
      const named = request.headers.get("X-Account-Id");
      if (named && named !== account.id) return forbidden();
      return ok({
        id: account.id,
        name: state.name,
        slug: state.slug,
        legalName: state.legalName,
        type: "Organization",
        status: state.status,
        defaultRegionCode: state.region.code,
        myRole: account.myRole,
        version: state.version,
        people: account.people,
      });
    },
  }),

  defineMockOperation<
    Record<string, never>,
    { name?: string; expectedVersion?: number },
    unknown
  >({
    id: "account.rename",
    contract: { kind: "openapi", operationId: "Accounts.RenameAccount" },
    method: "PUT",
    route: "/accounts/rename",
    async handle({ store, body }) {
      const state = stateOf(store);
      if (!canAdminister(store)) return forbidden();
      if (!writesOpen(state)) return closedRefusal();
      const name = (body?.name ?? "").trim();
      if (name === "" || name.length > 160)
        return problem(
          400,
          "common.validation",
          "The name needs 1 to 160 characters.",
        );
      if (body?.expectedVersion !== state.version) return stale();
      if (name !== state.name) {
        state.name = name;
        state.version += 1;
      }
      return noContent();
    },
  }),

  defineMockOperation<
    Record<string, never>,
    { legalName?: string | null; expectedVersion?: number },
    unknown
  >({
    id: "account.legal-name.set",
    contract: { kind: "openapi", operationId: "Accounts.SetLegalName" },
    method: "PUT",
    route: "/accounts/legal-name",
    async handle({ store, body }) {
      const state = stateOf(store);
      if (!canAdminister(store)) return forbidden();
      if (!writesOpen(state)) return closedRefusal();
      const legalName = (body?.legalName ?? "").trim();
      if (legalName.length > 200)
        return problem(
          400,
          "common.validation",
          "The legal name takes at most 200 characters.",
        );
      if (body?.expectedVersion !== state.version) return stale();
      const next = legalName === "" ? null : legalName;
      if (next !== state.legalName) {
        state.legalName = next;
        state.version += 1;
      }
      return noContent();
    },
  }),

  defineMockOperation({
    id: "account.members.list",
    contract: { kind: "openapi", operationId: "Accounts.ListMembers" },
    method: "GET",
    route: "/accounts/members",
    async handle({ store, query }) {
      if (!canAdminister(store)) return forbidden();
      const text = String(query.search ?? "")
        .trim()
        .toLowerCase();
      const limit = Math.min(Number(query.limit) || 50, 100);
      const offset = Number(query.cursor) || 0;
      const rows = stateOf(store)
        .members.filter((m) => !query.role || m.role === query.role)
        .filter((m) => !query.status || m.status === query.status)
        .filter(
          (m) =>
            !text ||
            m.name.toLowerCase().includes(text) ||
            m.email.toLowerCase().includes(text),
        );
      const items = rows.slice(offset, offset + limit);
      return ok({
        items: items.map((m) => memberWire(store, m)),
        nextCursor:
          offset + items.length < rows.length
            ? String(offset + items.length)
            : null,
        total: rows.length,
      });
    },
  }),

  defineMockOperation<
    { memberId: string },
    { role?: string; expectedVersion?: number },
    unknown
  >({
    id: "account.members.role",
    contract: { kind: "openapi", operationId: "Accounts.ChangeMemberRole" },
    method: "PUT",
    route: "/accounts/members/:memberId/role",
    async handle({ store, params, body }) {
      const state = stateOf(store);
      if (!canAdminister(store)) return forbidden();
      if (!writesOpen(state)) return closedRefusal();
      const member = state.members.find((m) => m.id === params.memberId);
      if (!member) return notFound("Member not found");
      if (!ROLES.includes(body?.role ?? ""))
        return problem(400, "common.validation", "Unknown role.");
      if (body?.expectedVersion !== member.version) return stale();
      if (
        member.role === "Owner" &&
        body?.role !== "Owner" &&
        member.status === "Active" &&
        ownersOf(state).length <= 1
      )
        return ruleRefusal(
          "Accounts_Owner_CannotDowngradeLastOwner",
          "An account needs at least one Owner.",
        );
      if (member.role !== body?.role) {
        member.role = body?.role ?? member.role;
        member.version += 1;
      }
      return noContent();
    },
  }),

  defineMockOperation<
    { memberId: string },
    { action?: string; expectedVersion?: number },
    unknown
  >({
    id: "account.members.status",
    contract: { kind: "openapi", operationId: "Accounts.SetMemberStatus" },
    method: "PUT",
    route: "/accounts/members/:memberId/status",
    async handle({ store, params, body }) {
      const state = stateOf(store);
      if (!canAdminister(store)) return forbidden();
      if (!writesOpen(state)) return closedRefusal();
      const member = state.members.find((m) => m.id === params.memberId);
      if (!member) return notFound("Member not found");
      const action = body?.action;
      if (
        action !== "Suspend" &&
        action !== "Reactivate" &&
        action !== "Remove"
      )
        return problem(400, "common.validation", "Unknown action.");
      if (body?.expectedVersion !== member.version) return stale();
      if (
        action !== "Reactivate" &&
        member.role === "Owner" &&
        member.status === "Active" &&
        ownersOf(state).length <= 1
      )
        return ruleRefusal(
          "Accounts_Owner_CannotRemoveLastOwner",
          "An account needs at least one Owner.",
        );
      if (action === "Remove")
        state.members = state.members.filter((m) => m !== member);
      else {
        member.status = action === "Suspend" ? "Suspended" : "Active";
        member.version += 1;
      }
      return noContent();
    },
  }),

  defineMockOperation<
    { memberId: string },
    { keepOwnerRole?: boolean; expectedVersion?: number; stepUpToken?: string },
    unknown
  >({
    id: "account.members.transfer",
    contract: { kind: "openapi", operationId: "Accounts.TransferOwnership" },
    method: "POST",
    route: "/accounts/members/:memberId/transfer-ownership",
    async handle({ store, params, body }) {
      const state = stateOf(store);
      if (!isOwner(store))
        return forbidden("Only the Owner can hand the account over.");
      if (!writesOpen(state)) return closedRefusal();
      const member = state.members.find((m) => m.id === params.memberId);
      if (!member) return notFound("Member not found");
      const me = state.members.find(
        (m) => m.userId === store.getCurrentUser().id,
      );
      if (member === me || member.status !== "Active")
        return problem(
          400,
          "accounts.transfer.target-inactive",
          "Only another active member can become the Owner.",
        );
      if (member.role === "Owner") return noContent();
      if (body?.expectedVersion !== member.version) return stale();
      const unproven = spendStepUpProof(
        store,
        body?.stepUpToken,
        "ManageAccountLifecycle",
      );
      if (unproven) return unproven;
      member.role = "Owner";
      member.version += 1;
      if (me && body?.keepOwnerRole !== true) {
        me.role = "Admin";
        me.version += 1;
      }
      return noContent();
    },
  }),

  defineMockOperation({
    id: "account.invitations.list",
    contract: { kind: "openapi", operationId: "Accounts.ListInvitations" },
    method: "GET",
    route: "/accounts/invitations",
    async handle({ store }) {
      if (!canAdminister(store)) return forbidden();
      return ok(
        stateOf(store)
          .invitations.filter((i) => i.status === "Pending")
          .map(invitationWire),
      );
    },
  }),

  defineMockOperation<
    Record<string, never>,
    { email?: string; role?: string; expiryDays?: number },
    unknown
  >({
    id: "account.invitations.create",
    contract: { kind: "openapi", operationId: "Accounts.InvitePerson" },
    method: "POST",
    route: "/accounts/invitations",
    async handle({ store, body }) {
      const state = stateOf(store);
      if (!canAdminister(store)) return forbidden();
      if (!writesOpen(state)) return closedRefusal();
      const email = (body?.email ?? "").trim().toLowerCase();
      const days = body?.expiryDays ?? 7;
      if (
        !/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(email) ||
        !ROLES.includes(body?.role ?? "") ||
        days < 1 ||
        days > 30
      )
        return problem(
          400,
          "common.validation",
          "The invitation is not valid.",
        );
      if (state.members.some((m) => m.email.toLowerCase() === email))
        return problem(
          409,
          "accounts.invitation.already-member",
          "That person is already a member.",
        );
      const existing = state.invitations.find(
        (i) => i.status === "Pending" && i.email === email,
      );
      if (existing)
        return ok({
          invitation: invitationWire(existing),
          token: null,
          existing: true,
        });
      state.sequence += 1;
      const now = store.getClock().isoNow();
      const row: InvitationRow = {
        id: `inv-${state.sequence}`,
        email,
        role: body?.role ?? "Member",
        status: "Pending",
        expiresAt: store.getClock().offsetMinutes(days * 1440),
        createdAt: now,
        version: 1,
        token: `mock-invite-token-${state.sequence}`,
      };
      state.invitations.push(row);
      return created({
        invitation: invitationWire(row),
        token: row.token,
        existing: false,
      });
    },
  }),

  defineMockOperation<
    { invitationId: string },
    { expectedVersion?: number },
    unknown
  >({
    id: "account.invitations.revoke",
    contract: { kind: "openapi", operationId: "Accounts.RevokeInvitation" },
    method: "POST",
    route: "/accounts/invitations/:invitationId/revoke",
    async handle({ store, params, body }) {
      const state = stateOf(store);
      if (!canAdminister(store)) return forbidden();
      if (!writesOpen(state)) return closedRefusal();
      const row = state.invitations.find(
        (i) => i.id === params.invitationId && i.status === "Pending",
      );
      if (!row) return notFound("Invitation not found");
      if (body?.expectedVersion !== row.version) return stale();
      row.status = "Revoked";
      row.version += 1;
      return noContent();
    },
  }),

  defineMockOperation<Record<string, never>, { token?: string }, unknown>({
    id: "account.invitations.accept",
    contract: { kind: "openapi", operationId: "Accounts.AcceptInvitation" },
    method: "POST",
    route: "/accounts/invitations/accept",
    async handle({ store, body }) {
      const state = stateOf(store);
      const row = state.invitations.find((i) => i.token === body?.token);
      const user = store.getCurrentUser();
      const invalid = problem(
        404,
        "accounts.invitation.invalid",
        "This invitation is no longer valid.",
      );
      if (!row || row.status !== "Pending") return invalid;
      if (Date.parse(row.expiresAt) < Date.parse(store.getClock().isoNow()))
        return invalid;
      if (!writesOpen(state)) return invalid;
      // Single use: spent now. The signed-in person is the invited one in the mock.
      row.status = "Accepted";
      row.version += 1;
      const already = state.members.some((m) => m.userId === user.id);
      if (!already)
        state.members.push({
          id: `am-${user.id}`,
          userId: user.id,
          name: user.name,
          email: user.email,
          role: row.role,
          status: "Active",
          version: 1,
        });
      return ok({
        accountId: currentAccount(store).id,
        alreadyMember: already,
      });
    },
  }),

  defineMockOperation({
    id: "account.lifecycle.get",
    contract: { kind: "openapi", operationId: "Accounts.GetLifecycle" },
    method: "GET",
    route: "/accounts/lifecycle",
    async handle({ store }) {
      if (!isOwner(store)) return forbidden("Only the Owner can see this.");
      const state = stateOf(store);
      return ok({
        name: state.name,
        status: state.status,
        version: state.version,
        members: state.members.length,
        pendingInvitations: state.invitations.filter(
          (i) => i.status === "Pending",
        ).length,
        workspaces: accountWorkspaces(store).length,
        routes: state.routes.length,
        reopenWindowDays: REOPEN_WINDOW_DAYS,
        closedAt: state.closedAt,
      });
    },
  }),

  defineMockOperation<
    Record<string, never>,
    { confirmName?: string; expectedVersion?: number; stepUpToken?: string },
    unknown
  >({
    id: "account.lifecycle.close",
    contract: { kind: "openapi", operationId: "Accounts.Close" },
    method: "POST",
    route: "/accounts/lifecycle/close",
    async handle({ store, body }) {
      const state = stateOf(store);
      if (!isOwner(store))
        return forbidden("Only the Owner can close the account.");
      if (!writesOpen(state)) return closedRefusal();
      if (body?.expectedVersion !== state.version) return stale();
      if ((body?.confirmName ?? "") !== state.name)
        return problem(
          400,
          "accounts.close.name-mismatch",
          "The name does not match.",
        );
      const unproven = spendStepUpProof(
        store,
        body?.stepUpToken,
        "ManageAccountLifecycle",
      );
      if (unproven) return unproven;
      state.status = "Closed";
      state.closedAt = store.getClock().isoNow();
      state.version += 1;
      setWorkspaceStatus(store, "Closed");
      return noContent();
    },
  }),

  defineMockOperation<
    Record<string, never>,
    { expectedVersion?: number; stepUpToken?: string; reason?: string },
    unknown
  >({
    id: "account.lifecycle.reopen",
    contract: { kind: "openapi", operationId: "Accounts.Reopen" },
    method: "POST",
    route: "/accounts/lifecycle/reopen",
    async handle({ store, body }) {
      const state = stateOf(store);
      if (!isOwner(store))
        return forbidden("Only the Owner can reopen the account.");
      if (state.status !== "Closed") return noContent();
      if (body?.expectedVersion !== state.version) return stale();
      const closedAt = Date.parse(state.closedAt ?? store.getClock().isoNow());
      if (
        Date.parse(store.getClock().isoNow()) >
        closedAt + REOPEN_WINDOW_DAYS * DAY
      )
        return forbidden("The reopen window has ended.");
      const unproven = spendStepUpProof(
        store,
        body?.stepUpToken,
        "ManageAccountLifecycle",
      );
      if (unproven) return unproven;
      state.status = "Active";
      state.closedAt = null;
      state.version += 1;
      setWorkspaceStatus(store, "Active");
      return noContent();
    },
  }),

  defineMockOperation({
    id: "account.region.get",
    contract: { kind: "openapi", operationId: "Accounts.GetRegion" },
    method: "GET",
    route: "/accounts/region",
    async handle({ store }) {
      if (!canAdminister(store)) return forbidden();
      const { region } = stateOf(store);
      return ok({
        defaultRegionCode: region.code,
        version: region.version,
        supported: REGIONS,
      });
    },
  }),

  defineMockOperation<
    Record<string, never>,
    { regionCode?: string; expectedVersion?: number },
    unknown
  >({
    id: "account.region.set",
    contract: { kind: "openapi", operationId: "Accounts.SetRegion" },
    method: "PUT",
    route: "/accounts/region",
    async handle({ store, body }) {
      const state = stateOf(store);
      if (!canAdminister(store)) return forbidden();
      if (!writesOpen(state)) return closedRefusal();
      if (!REGIONS.some((r) => r.code === body?.regionCode))
        return problem(
          400,
          "accounts.region.unsupported",
          "That region is not supported.",
        );
      if (body?.expectedVersion !== state.region.version) return stale();
      if (state.region.code !== body?.regionCode) {
        state.region = {
          code: body?.regionCode ?? null,
          version: state.region.version + 1,
        };
        state.version += 1;
      }
      return noContent();
    },
  }),

  defineMockOperation({
    id: "account.routes.list",
    contract: { kind: "openapi", operationId: "Accounts.ListRoutes" },
    method: "GET",
    route: "/accounts/routes",
    async handle({ store }) {
      if (!canAdminister(store)) return forbidden();
      return ok({
        routes: stateOf(store).routes,
        workspaces: accountWorkspaces(store).map((w) => ({
          id: w.id,
          name: w.name,
          slug: w.slug,
          status: store.isWorkspaceArchived(w.id) ? "Archived" : "Active",
        })),
      });
    },
  }),

  defineMockOperation<
    Record<string, never>,
    { slug?: string; workspaceId?: string; isDefault?: boolean },
    unknown
  >({
    id: "account.routes.create",
    contract: { kind: "openapi", operationId: "Accounts.CreateRoute" },
    method: "POST",
    route: "/accounts/routes",
    async handle({ store, body }) {
      const state = stateOf(store);
      if (!canAdminister(store)) return forbidden();
      if (!writesOpen(state)) return closedRefusal();
      const slug = (body?.slug ?? "").trim().toLowerCase();
      if (!/^[a-z0-9](?:[a-z0-9-]*[a-z0-9])?$/.test(slug))
        return problem(400, "common.validation", "The address is not valid.");
      if (state.routes.some((r) => r.slug === slug))
        return problem(
          409,
          "accounts.route.slug-taken",
          "That address is taken.",
        );
      if (
        body?.workspaceId &&
        !accountWorkspaces(store).some((w) => w.id === body.workspaceId)
      )
        return problem(
          409,
          "accounts.route.workspace-foreign",
          "That workspace is not in this account.",
        );
      state.sequence += 1;
      const makeDefault = body?.isDefault === true || state.routes.length === 0;
      if (makeDefault) for (const r of state.routes) r.isDefault = false;
      const row: RouteRow = {
        id: `route-${state.sequence}`,
        slug,
        workspaceId: body?.workspaceId ?? null,
        isDefault: makeDefault,
        version: 1,
      };
      state.routes.push(row);
      return created(row);
    },
  }),

  defineMockOperation<
    { routeId: string },
    { change?: string; workspaceId?: string; expectedVersion?: number },
    unknown
  >({
    id: "account.routes.change",
    contract: { kind: "openapi", operationId: "Accounts.ChangeRoute" },
    method: "POST",
    route: "/accounts/routes/:routeId/change",
    async handle({ store, params, body }) {
      const state = stateOf(store);
      if (!canAdminister(store)) return forbidden();
      if (!writesOpen(state)) return closedRefusal();
      const route = state.routes.find((r) => r.id === params.routeId);
      if (!route) return notFound("Route not found");
      if (body?.expectedVersion !== route.version) return stale();
      switch (body?.change) {
        case "Link":
          if (!accountWorkspaces(store).some((w) => w.id === body.workspaceId))
            return problem(
              409,
              "accounts.route.workspace-foreign",
              "That workspace is not in this account.",
            );
          route.workspaceId = body.workspaceId ?? null;
          break;
        case "Unlink":
          route.workspaceId = null;
          break;
        case "MakeDefault":
          for (const r of state.routes) r.isDefault = r === route;
          break;
        case "Delete":
          state.routes = state.routes.filter((r) => r !== route);
          return noContent();
        default:
          return problem(400, "common.validation", "Unknown change.");
      }
      route.version += 1;
      return noContent();
    },
  }),

  defineMockOperation<
    { domainId: string },
    { enabled?: boolean; expectedVersion?: number },
    unknown
  >({
    id: "account.sso.domains.autoJoin",
    contract: { kind: "openapi", operationId: "Accounts.SetDomainAutoJoin" },
    method: "PUT",
    route: "/accounts/security-policy/sso/domains/:domainId/auto-join",
    async handle({ store, params, body }) {
      if (!isOwner(store)) return forbidden("Only the Owner can change this.");
      if (!writesOpen(stateOf(store))) return closedRefusal();
      const row = store.auth.sso.domains.find((d) => d.id === params.domainId);
      if (!row) return notFound("Domain not found");
      if (body?.expectedVersion !== row.autoJoinVersion) return stale();
      if (row.status !== "Verified")
        return problem(
          422,
          "accounts.domain.not-verified",
          "Verify the domain first.",
        );
      if (row.autoJoin !== (body?.enabled === true)) {
        row.autoJoin = body?.enabled === true;
        row.autoJoinVersion += 1;
      }
      return noContent();
    },
  }),
];

/**
 * Directory provisioning (SCIM) setup, next to single sign-on:
 *
 *   GET    /accounts/security-policy/scim              the setup, never the token
 *   POST   /accounts/security-policy/scim/token        turn on or rotate (the only answer with a token)
 *   DELETE /accounts/security-policy/scim/token        revoke
 *   PUT    /accounts/security-policy/scim/workspaces   where provisioned people go
 */
import { defineMockOperation } from "../../operations/types";
import { noContent, ok } from "../../transport/create-response";
import type { MockStore } from "../../state/mock-store";
import { identityProblem } from "../identity/auth-flow.handlers";

const BASE = "/accounts/security-policy/scim";
const URL = "http://localhost/scim/v2";

interface ScimState {
  on: boolean;
  workspaceIds: string[];
  role: string;
}

const states = new WeakMap<MockStore, ScimState>();
const stateOf = (store: MockStore): ScimState => {
  let state = states.get(store);
  if (!state) {
    state = { on: false, workspaceIds: [], role: "Member" };
    states.set(store, state);
  }
  return state;
};

const forbidden = () =>
  identityProblem(
    403,
    "forbidden",
    "Only an account Owner or security administrator can change this.",
  );

export const accountScimOperations = [
  defineMockOperation({
    id: "account.scim.get",
    contract: { kind: "openapi", operationId: "Accounts.GetScim" },
    method: "GET",
    route: BASE,
    async handle({ store }) {
      if (!store.auth.accountOwner) return forbidden();
      const state = stateOf(store);
      return ok({
        on: state.on,
        planIncluded: store.billing.planCode === "enterprise",
        hasVerifiedDomain: store.auth.sso.domains.some(
          (domain) => domain.status === "Verified",
        ),
        lastSyncAt: null,
        defaultWorkspaceIds: state.workspaceIds,
        defaultWorkspaceRole: state.role,
        workspaces: [],
        recentFailures: [],
        baseUrl: URL,
      });
    },
  }),

  defineMockOperation({
    id: "account.scim.token.issue",
    contract: { kind: "openapi", operationId: "Accounts.IssueScimToken" },
    method: "POST",
    route: `${BASE}/token`,
    async handle({ store }) {
      if (!store.auth.accountOwner) return forbidden();
      const state = stateOf(store);
      if (!state.on && store.billing.planCode !== "enterprise")
        return identityProblem(
          403,
          "plan.feature_not_enabled",
          "Directory provisioning is part of the Enterprise plan.",
        );
      state.on = true;
      return ok({ token: "scim_mock-token", baseUrl: URL });
    },
  }),

  defineMockOperation({
    id: "account.scim.token.revoke",
    contract: { kind: "openapi", operationId: "Accounts.RevokeScimToken" },
    method: "DELETE",
    route: `${BASE}/token`,
    async handle({ store }) {
      if (!store.auth.accountOwner) return forbidden();
      stateOf(store).on = false;
      return noContent();
    },
  }),

  defineMockOperation<
    Record<string, never>,
    { workspaceIds?: string[]; role?: string },
    unknown
  >({
    id: "account.scim.workspaces.set",
    contract: { kind: "openapi", operationId: "Accounts.SetScimWorkspaces" },
    method: "PUT",
    route: `${BASE}/workspaces`,
    async handle({ body, store }) {
      if (!store.auth.accountOwner) return forbidden();
      const state = stateOf(store);
      state.workspaceIds = body?.workspaceIds ?? [];
      state.role = body?.role ?? "Member";
      return noContent();
    },
  }),
];

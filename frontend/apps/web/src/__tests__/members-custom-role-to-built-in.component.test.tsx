import { afterEach, beforeAll, describe, expect, it, vi } from "vitest";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { AccountScopeProvider } from "@notrelix/query";
import { I18nProvider } from "@notrelix/i18n";
import { ThemeProvider } from "@notrelix/ui-web";
import { endpoints } from "@notrelix/contracts";
import {
  fireEvent,
  renderPureUi,
  screen,
  waitFor,
  within,
} from "@notrelix/testing";
import { webCatalogs } from "../i18n/catalogs";

interface Row {
  id: string;
  userId: string;
  name: string;
  role: string;
  membership: string;
  version: number;
}

const h = vi.hoisted(() => ({
  api: null as unknown,
  toasts: [] as string[],
  rows: [] as unknown[],
}));

vi.mock("@notrelix/runtime-web", () => ({
  useAppRuntime: () => ({ api: { api: h.api, endpoints } }),
}));
vi.mock("sonner", () => ({
  toast: {
    success: (message: string) => h.toasts.push(message),
    error: (message: string) => h.toasts.push(message),
  },
}));
vi.mock("@tanstack/react-router", () => ({
  useNavigate: () => () => undefined,
  useSearch: () => ({}),
}));
vi.mock("@/providers/workspace-provider", () => ({
  useWorkspaceContext: () => ({
    workspaceId: "ws-1",
    workspace: { name: "Acme", memberCount: 2 },
  }),
}));
vi.mock("@/shell/workspace/use-workspace-viewer", () => ({
  useWorkspaceViewer: () => {
    const members = {
      data: h.rows,
      isError: false,
      isSuccess: true,
      isPending: false,
      refetch: () => Promise.resolve(),
    };
    return {
      userId: "u-owner",
      role: "owner",
      mine: members,
      canListMembers: true,
      members,
      can: () => true,
    };
  },
}));
vi.mock("@/shell/workspace/use-setup-frame", () => ({
  useSetupFrame: () => ({}),
}));
vi.mock("../routes/workspaces/$workspaceId/billing/seat-invite", () => ({
  SeatInviteDialog: () => null,
}));
vi.mock("@notrelix/features-workspace/web", async (original) => ({
  ...(await original<object>()),
  WorkspaceSetupFrame: ({ children }: { children: unknown }) => children,
}));

import { MembersPage } from "../routes/workspaces/$workspaceId/members";

const member = (over: Partial<Row>): Row => ({
  id: "u-owner",
  userId: "u-owner",
  name: "Owen Owner",
  role: "owner",
  membership: "active",
  version: 1,
  ...over,
});
const guest = member({
  id: "u-gina",
  userId: "u-gina",
  name: "Gina Guest",
  role: "guest",
  version: 7,
});

beforeAll(() => {
  Element.prototype.scrollIntoView = () => undefined;
  Element.prototype.hasPointerCapture = () => false;
  Element.prototype.releasePointerCapture = () => undefined;
});
afterEach(() => {
  h.toasts.length = 0;
});

/** A producer that keeps the member's role, version and custom role, and answers a stale version with 412. */
function open(refuse: { role?: () => unknown; removal?: () => unknown } = {}) {
  const calls: string[] = [];
  let stored = guest;
  let held = true;
  const show = () => {
    h.rows = [member({}), stored];
  };
  show();
  h.api = {
    get: vi.fn(async (url: string) => {
      if (url.endsWith("/roles"))
        return {
          customRolesEnabled: true,
          roles: [
            {
              id: "r-partner",
              kind: "Custom",
              name: "Partner",
              baseRole: "Guest",
              status: "Active",
              addedActions: [],
              removedActions: [],
              holderUserIds: held ? ["u-gina"] : [],
            },
          ],
        };
      if (url.includes("permission")) return { actions: [] };
      return [];
    }),
    post: vi.fn(),
    put: vi.fn(),
    patch: vi.fn(async (_url: string, body: { expectedVersion: number }) => {
      calls.push(`built-in role, version ${body.expectedVersion}`);
      const refusal = refuse.role?.();
      if (refusal) throw refusal;
      if (body.expectedVersion !== stored.version)
        throw Object.assign(new Error("stale"), { status: 412 });
      if (stored.role !== "member")
        stored = { ...stored, role: "member", version: stored.version + 1 };
      show();
    }),
    delete: vi.fn(async () => {
      calls.push("take the custom role off");
      const refusal = refuse.removal?.();
      if (refusal) throw refusal;
      held = false;
    }),
  };
  const client = new QueryClient({
    defaultOptions: { queries: { retry: false }, mutations: { retry: false } },
  });
  renderPureUi(
    <QueryClientProvider client={client}>
      <AccountScopeProvider accountId="acc-test">
        <I18nProvider catalogs={webCatalogs} initialLocale="en">
          <ThemeProvider target={null}>
            <MembersPage />
          </ThemeProvider>
        </I18nProvider>
      </AccountScopeProvider>
    </QueryClientProvider>,
  );
  return { calls, stillHeld: () => held };
}

async function chooseMember() {
  const row = await screen.findByRole("row", { name: /Gina Guest/ });
  await waitFor(() =>
    expect(within(row).getByRole("combobox").textContent).toContain("Partner"),
  );
  fireEvent.keyDown(within(row).getByRole("combobox"), { key: "Enter" });
  fireEvent.click(await screen.findByRole("option", { name: /^Member/ }));
  await confirm();
}

const confirm = async () =>
  fireEvent.click(
    within(await screen.findByRole("alertdialog")).getByRole("button", {
      name: "Change role",
    }),
  );

const refusal = (ruleCode: string) => () =>
  Object.assign(new Error("rule"), {
    status: 400,
    details: { errorCode: "business_rule.violation", ruleCode },
  });

describe("Members: a built-in role for a person who holds a custom one", () => {
  it("saves the built-in role first and takes the custom role off last", async () => {
    const { calls, stillHeld } = open();
    await chooseMember();

    await waitFor(() => expect(h.toasts).toHaveLength(1));
    expect(calls).toEqual([
      "built-in role, version 7",
      "take the custom role off",
    ]);
    expect(stillHeld()).toBe(false);
  });

  it.each([
    [
      "Workspaces_Member_SeatUnavailable",
      "No seat of this plan is free for this role. An Owner can upgrade the plan, or you can free a seat by removing someone. Nothing changed.",
    ],
    [
      "Workspaces_Member_SeatsOnHold",
      "New members and guests are on hold because a payment of this account is overdue. An Owner can settle it in Plans and billing. Nothing changed.",
    ],
  ])(
    "keeps the custom role and names the reason when the plan answers %s",
    async (code, words) => {
      const { calls, stillHeld } = open({ role: refusal(code) });
      await chooseMember();

      expect((await screen.findByRole("alert")).textContent).toBe(words);
      expect(calls).toEqual(["built-in role, version 7"]);
      expect(stillHeld()).toBe(true);
      expect(h.toasts).toEqual([]);
    },
  );

  it("says the custom role still applies when only taking it off failed, and a repeat finishes", async () => {
    let failing = true;
    const { calls, stillHeld } = open({
      removal: () => (failing ? new Error("offline") : null),
    });
    await chooseMember();

    const alert = await screen.findByRole("alert");
    expect(alert.textContent).toBe(
      "“Partner” still applies, so Gina Guest's permissions are the same as before. The new role is saved and takes over once “Partner” is taken off. Try again.",
    );
    expect(h.toasts).toEqual([]);

    failing = false;
    await confirm();
    await waitFor(() => expect(h.toasts).toHaveLength(1));
    // The repeat quotes the version the first write left behind, so it is not refused as stale.
    expect(calls).toEqual([
      "built-in role, version 7",
      "take the custom role off",
      "built-in role, version 8",
      "take the custom role off",
    ]);
    expect(stillHeld()).toBe(false);
  });
});

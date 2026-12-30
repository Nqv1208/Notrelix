import { act } from "react";
import { createRoot, type Root } from "react-dom/client";
import { afterEach, describe, expect, it, vi } from "vitest";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { AccountScopeProvider } from "@notrelix/query";
import { I18nProvider } from "@notrelix/i18n";
import { ThemeProvider } from "@notrelix/ui-web";
import { endpoints } from "@notrelix/contracts";
import { webCatalogs } from "../i18n/catalogs";

(
  globalThis as typeof globalThis & { IS_REACT_ACT_ENVIRONMENT?: boolean }
).IS_REACT_ACT_ENVIRONMENT = true;

const h = vi.hoisted(() => ({
  api: null as unknown,
  role: "owner" as "owner" | "admin",
  used: 7,
}));

vi.mock("@notrelix/runtime-web", () => ({
  useAppRuntime: () => ({ api: { api: h.api, endpoints } }),
}));
vi.mock("@tanstack/react-router", () => ({
  useNavigate: () => () => undefined,
}));
vi.mock("@/providers/workspace-provider", () => ({
  useWorkspaceContext: () => ({ workspaceId: "ws-1" }),
}));
vi.mock("@/shell/workspace/use-workspace-viewer", () => ({
  useWorkspaceViewer: () => ({ role: h.role }),
}));
vi.mock("@/shell/workspace/use-setup-frame", () => ({
  useSetupFrame: () => ({}),
}));
vi.mock("@notrelix/features-workspace/web", async (original) => ({
  ...(await original<object>()),
  WorkspaceSetupFrame: ({ children }: { children: unknown }) => children,
}));
vi.mock("@notrelix/work-management-state", async (original) => ({
  ...(await original<object>()),
  useWorkspaceBoards: () => ({ data: [] }),
  useWorkspaceWideAutomations: () => ({
    rules: [
      {
        id: "r-1",
        name: "Tell n8n",
        trigger: "ItemCreated",
        actionTypes: ["Webhook"],
        webhookPath: "sales/new",
        slackChannel: null,
        boardId: null,
        enabled: true,
        disabledReason: null,
        version: 1,
        invalidCode: null,
      },
    ],
    isLoading: false,
    isError: false,
    forbidden: false,
    refetch: () => Promise.resolve(),
    slackConnections: { status: "ready", data: [] },
    setEnabled: async () => {
      h.used -= 1;
      return { ok: true };
    },
    automationSwitch: { status: "ready", paused: false, pausedAt: null },
    openRuleId: null,
    openRuns: () => undefined,
    runs: { status: "ready", data: [] },
  }),
}));

import { AutomationsPage } from "../routes/workspaces/$workspaceId/automations";

const CAPABILITIES = "/workspaces/ws-1/billing/capabilities";

let root: Root | null = null;
let host: HTMLDivElement | null = null;
afterEach(() => {
  act(() => root?.unmount());
  host?.remove();
  root = null;
  host = null;
});

async function flush() {
  for (let i = 0; i < 20; i += 1)
    await act(async () => {
      await new Promise((r) => setTimeout(r, 0));
    });
}

async function open(role: "owner" | "admin", used: number) {
  h.role = role;
  h.used = used;
  const get = vi.fn(async (_url: string) => [
    {
      code: "AUTOMATION_RULE",
      isGranted: true,
      isUnlimited: false,
      limit: 5,
      used: h.used,
      remaining: 0,
    },
  ]);
  h.api = { get, post: vi.fn(), patch: vi.fn(), delete: vi.fn() };
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false }, mutations: { retry: false } },
  });
  host = document.createElement("div");
  document.body.append(host);
  root = createRoot(host);
  act(() => {
    root?.render(
      <QueryClientProvider client={queryClient}>
        <AccountScopeProvider accountId="acc-test">
          <I18nProvider catalogs={webCatalogs} initialLocale="en">
            <ThemeProvider target={null}>
              <AutomationsPage />
            </ThemeProvider>
          </I18nProvider>
        </AccountScopeProvider>
      </QueryClientProvider>,
    );
  });
  await flush();
  return get;
}

async function turnOff() {
  const control = document.body.querySelector<HTMLElement>(
    '[role="switch"][aria-checked="true"]',
  );
  expect(control, "the switch of the rule").not.toBeNull();
  await act(async () => control?.click());
  await flush();
}

const words = () => document.body.textContent;

describe("The plan limit on the Automation page (UC-AUT-M03)", () => {
  it("tells the Owner that more rules are on than the plan allows, and links to the plans", async () => {
    await open("owner", 7);
    expect(words()).toContain(
      "7 rules are on in this account, and your plan allows 5",
    );
    expect(
      document.body.querySelector('a[href="/workspaces/ws-1/billing"]'),
    ).not.toBeNull();
  });

  it("reads the number again after a rule is turned off, and the notice goes at the limit", async () => {
    await open("owner", 6);
    expect(words()).toContain("6 rules are on in this account");
    await turnOff();
    expect(words()).not.toContain("your plan allows");
  });

  it("does not ask for the limit for an Admin, who may not read billing", async () => {
    const get = await open("admin", 7);
    expect(words()).toContain("Tell n8n");
    await turnOff();
    expect(words()).not.toContain("your plan allows");
    expect(get.mock.calls.map(([url]) => url)).not.toContain(CAPABILITIES);
  });
});

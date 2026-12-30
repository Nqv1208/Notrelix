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
}));

vi.mock("@notrelix/runtime-web", () => ({
  useAppRuntime: () => ({ api: { api: h.api, endpoints } }),
}));
vi.mock("@tanstack/react-router", () => ({
  useNavigate: () => () => undefined,
  useSearch: () => ({ tab: "invitations" }),
}));
vi.mock("@/providers/workspace-provider", () => ({
  useWorkspaceContext: () => ({
    workspaceId: "ws-1",
    workspace: { name: "Acme", memberCount: 1 },
  }),
}));
vi.mock("@/shell/workspace/use-workspace-viewer", () => {
  const query = {
    data: [
      {
        id: "u-owner",
        userId: "u-owner",
        name: "Owner",
        role: "owner",
        membership: "active",
        version: 1,
      },
    ],
    isError: false,
    isSuccess: true,
    isPending: false,
    refetch: () => Promise.resolve(),
  };
  return {
    useWorkspaceViewer: () => ({
      userId: "u-owner",
      role: h.role,
      mine: query,
      canListMembers: true,
      members: query,
      can: () => true,
    }),
  };
});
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

function mount() {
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
              <MembersPage />
            </ThemeProvider>
          </I18nProvider>
        </AccountScopeProvider>
      </QueryClientProvider>,
    );
  });
}

const READS: Record<string, unknown> = {
  "/workspaces/ws-1/billing/capabilities": [
    {
      code: "MEMBER_SEAT",
      isGranted: true,
      isUnlimited: false,
      limit: 10,
      used: 8,
      remaining: 2,
    },
    {
      code: "GUEST_SEAT",
      isGranted: true,
      isUnlimited: false,
      limit: 5,
      used: 0,
      remaining: 5,
    },
  ],
  "/workspaces/ws-1/billing/subscription": { planCode: "pro", planName: "Pro" },
};

async function openInvite(role: "owner" | "admin", overdue?: object) {
  h.role = role;
  const get = vi.fn(async (url: string) => {
    if (url.endsWith("/billing/managers"))
      return role === "owner"
        ? [{ userId: "u-owner", name: "Owner", isOwner: true }]
        : [{ userId: "u-else", name: "Lan", isOwner: true }];
    if (url.endsWith("/billing/subscription") && overdue)
      return { ...(READS[url] as object), overdue };
    return (
      READS[url] ??
      (url.includes("/invitations") ? { items: [], nextCursor: null } : [])
    );
  });
  h.api = { get, post: vi.fn(), patch: vi.fn(), delete: vi.fn() };
  mount();
  await flush();
  await act(async () =>
    Array.from(document.body.querySelectorAll("button"))
      .find((candidate) => candidate.textContent?.trim() === "Invite people")
      ?.click(),
  );
  expect(document.body.querySelector("textarea"), "the dialog").not.toBeNull();
  return get.mock.calls.map(([url]) => url);
}

describe("Free seats in the invitation dialog", () => {
  it("shows a billing manager the free seats of the plan", async () => {
    await openInvite("owner");
    expect(document.body.textContent).toContain(
      "2 of 10 member seats are free.",
    );
  });

  it("tells the Owner of an account with an overdue payment that nobody new can join", async () => {
    await openInvite("owner", { newMembersRefused: true });
    expect(document.body.textContent).toContain("A payment is overdue");
    expect(document.body.textContent).not.toContain("member seats are free");
  });

  it("says nothing about seats to a person who is no billing manager", async () => {
    const urls = await openInvite("admin");
    expect(document.body.textContent).not.toContain("member seats");
    expect(urls).not.toContain("/workspaces/ws-1/billing/subscription");
  });
});

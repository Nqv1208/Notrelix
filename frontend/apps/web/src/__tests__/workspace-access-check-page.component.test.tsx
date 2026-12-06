import { act } from "react";
import { createRoot, type Root } from "react-dom/client";
import { afterEach, beforeAll, describe, expect, it, vi } from "vitest";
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
  role: "owner" as string | null,
}));

vi.mock("@notrelix/runtime-web", () => ({
  useAppRuntime: () => ({ api: { api: h.api, endpoints } }),
}));
vi.mock("@tanstack/react-router", () => ({
  useNavigate: () => vi.fn(async () => undefined),
  useSearch: () => ({}),
}));
vi.mock("@notrelix/work-management-state", async (original) => ({
  ...(await original<Record<string, unknown>>()),
  useWorkspaceBoards: () => ({ data: [] }),
}));
vi.mock("@/providers/workspace-provider", () => ({
  useWorkspaceContext: () => ({
    workspaceId: "ws-1",
    workspace: { id: "ws-1", name: "Acme", version: 7, memberCount: 3 },
    isLoading: false,
    isError: false,
    refetch: () => Promise.resolve(),
  }),
}));
vi.mock("@/shell/workspace/use-workspace-viewer", () => ({
  useWorkspaceViewer: () => ({
    userId: "u-viewer",
    role: h.role,
    canListMembers: true,
    can: () => true,
  }),
}));
vi.mock("@/shell/workspace/use-setup-frame", () => ({
  useSetupFrame: () => ({
    workspaceId: "ws-1",
    workspaceName: "Acme",
    active: "access",
    counts: {},
    links: {},
  }),
}));
vi.mock("@notrelix/features-workspace/web", async (original) => {
  const actual = await original<Record<string, unknown>>();
  return {
    ...actual,
    WorkspaceSetupFrame: ({ children }: { children: unknown }) => children,
  };
});

import { AccessCheckPage } from "../routes/workspaces/$workspaceId/access";

beforeAll(() => {
  Element.prototype.scrollIntoView = () => undefined;
  Element.prototype.hasPointerCapture = () => false;
  Element.prototype.releasePointerCapture = () => undefined;
});

let root: Root | null = null;
let host: HTMLDivElement | null = null;
afterEach(() => {
  act(() => root?.unmount());
  host?.remove();
  document.body.innerHTML = "";
  root = null;
  host = null;
});

async function flush() {
  for (let i = 0; i < 20; i += 1)
    await act(async () => {
      await new Promise((r) => setTimeout(r, 0));
    });
}

async function mount(role: string | null) {
  h.role = role;
  h.api = {
    get: vi.fn(async () => []),
    post: vi.fn(),
    patch: vi.fn(),
    put: vi.fn(),
    delete: vi.fn(),
  };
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
              <AccessCheckPage />
            </ThemeProvider>
          </I18nProvider>
        </AccountScopeProvider>
      </QueryClientProvider>,
    );
  });
  await flush();
}

const FORBIDDEN =
  "Only the workspace Owner and Admins can use the access check.";

describe("Access check page", () => {
  it("UC-GOV-E13 tells a Member only the Owner and Admins may use it", async () => {
    await mount("member");
    expect(document.querySelector('[role="alert"]')?.textContent).toBe(
      FORBIDDEN,
    );
  });

  it("UC-GOV-E13 tells a Guest the same", async () => {
    await mount("guest");
    expect(document.querySelector('[role="alert"]')?.textContent).toBe(
      FORBIDDEN,
    );
  });

  it("UC-GOV-E13 shows an Admin the empty prompt, not a refusal, and asks the server nothing yet", async () => {
    await mount("admin");
    expect(document.querySelector('[role="alert"]')).toBeNull();
    expect(document.body.textContent).toContain(
      "Choose a person, an action and an object",
    );
    const api = h.api as { post: ReturnType<typeof vi.fn> };
    expect(api.post).not.toHaveBeenCalled();
  });

  it("UC-GOV-E13 does not say refused before the role is known", async () => {
    await mount(null);
    expect(document.querySelector('[role="alert"]')).toBeNull();
  });
});

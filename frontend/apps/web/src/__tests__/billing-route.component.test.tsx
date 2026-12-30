import { act } from "react";
import { createRoot, type Root } from "react-dom/client";
import { afterEach, describe, expect, it, vi } from "vitest";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { I18nProvider } from "@notrelix/i18n";
import { AppError } from "@notrelix/kernel";
import { webCatalogs } from "../i18n/catalogs";

(
  globalThis as typeof globalThis & { IS_REACT_ACT_ENVIRONMENT?: boolean }
).IS_REACT_ACT_ENVIRONMENT = true;

const h = vi.hoisted(() => ({ get: null as unknown, hideNav: false }));

vi.mock("@notrelix/runtime-web", () => ({
  useAppRuntime: () => ({ api: { api: { get: h.get } } }),
}));
vi.mock("@tanstack/react-router", () => ({
  useNavigate: () => vi.fn(async () => undefined),
  useSearch: () => ({}),
}));
vi.mock("@/providers/workspace-provider", () => ({
  useWorkspaceContext: () => ({ workspaceId: "ws-1" }),
}));
vi.mock("@/shell/workspace/use-setup-frame", () => ({
  useSetupFrame: () => ({}),
}));
vi.mock("@notrelix/features-workspace/web", async (original) => {
  const actual = await original<Record<string, unknown>>();
  return {
    ...actual,
    WorkspaceSetupFrame: (props: {
      hideNav?: boolean;
      children: React.ReactNode;
    }) => {
      h.hideNav = props.hideNav === true;
      return props.children;
    },
  };
});

import { BillingPage } from "../routes/workspaces/$workspaceId/billing";

let root: Root | null = null;
let container: HTMLDivElement;

async function open(failure: AppError) {
  h.get = vi.fn(async (url: string) => {
    if (url.includes("/billing")) throw failure;
    return [];
  });
  container = document.createElement("div");
  document.body.appendChild(container);
  root = createRoot(container);
  await act(async () => {
    root!.render(
      <I18nProvider catalogs={webCatalogs} initialLocale="en">
        <QueryClientProvider client={new QueryClient()}>
          <BillingPage />
        </QueryClientProvider>
      </I18nProvider>,
    );
  });
  await act(async () => new Promise((resolve) => setTimeout(resolve, 20)));
}

afterEach(() => {
  act(() => root?.unmount());
  container.remove();
});

describe("Plans and billing route", () => {
  it("tells a member without the right that it is not theirs, with no settings nav and no billing controls", async () => {
    await open(new AppError({ kind: "forbidden", message: "no", status: 403 }));
    expect(h.hideNav).toBe(true);
    expect(container.textContent).toMatch(/account owner/i);
    expect(container.textContent).not.toMatch(
      /Cancel subscription|Payment method/,
    );
  });

  it("shows a failed read as an error that can be retried, and keeps the nav", async () => {
    await open(new AppError({ kind: "server", message: "down", status: 500 }));
    expect(h.hideNav).toBe(false);
    expect(
      [...container.querySelectorAll("button")].some((button) =>
        /try again|retry|reload/i.test(button.textContent ?? ""),
      ),
    ).toBe(true);
  });
});

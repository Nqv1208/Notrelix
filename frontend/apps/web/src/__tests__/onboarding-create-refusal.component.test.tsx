import { act } from "react";
import { createRoot, type Root } from "react-dom/client";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { I18nProvider } from "@notrelix/i18n";
import {
  onboardingCopy,
  workspaceShellCopy,
} from "@notrelix/features-workspace/web";
import { webCatalogs } from "../i18n/catalogs";

// Continue on the first step of the company setup: the server can refuse the new workspace for several reasons,
// and each must read as itself (a full plan used to read as "this address is taken", for ever).
const h = vi.hoisted(() => ({
  refusal: null as unknown,
  check: { status: "free" } as { status: string; suggestion?: string },
  workspaces: [] as unknown,
  posts: [] as { url: string; body: unknown }[],
  puts: [] as { url: string; body: unknown }[],
  putFails: false,
  navigated: [] as unknown[],
}));

vi.mock("@tanstack/react-router", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@tanstack/react-router")>()),
  useNavigate: () => async (to: unknown) => void h.navigated.push(to),
}));
vi.mock("@notrelix/features-auth", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@notrelix/features-auth")>()),
  useCurrentUser: () => ({ name: "An", email: "an@example.com" }),
}));
vi.mock("@/shell/guards/auth-guard", () => ({
  AuthGuard: ({ children }: { children: React.ReactNode }) => children,
}));
vi.mock("@notrelix/runtime-web", () => {
  const api = {
    get: async (url: string) => {
      if (url.includes("slug-check")) return h.check;
      if (url.includes("onboarding-draft")) return { draft: null };
      if (url.includes("bootstrap")) return { accountId: "acc-1" };
      if (url.endsWith("/accounts/acc-1/workspaces")) {
        if (h.workspaces instanceof Error) throw h.workspaces;
        return h.workspaces;
      }
      throw new Error(`Unexpected read: ${url}`);
    },
    post: async (url: string, body: unknown) => {
      h.posts.push({ url, body });
      if (h.refusal) throw h.refusal;
      return "ws-new";
    },
    put: async (url: string, body: unknown) => {
      h.puts.push({ url, body });
      if (h.putFails) throw new Error("not kept");
    },
    delete: async () => undefined,
  };
  // One client for all renders, as in the app: the address check runs again when it changes.
  const runtime = { api: { api, endpoints: { auth: {} } } };
  return { useAppRuntime: () => runtime };
});

import { OnboardingPage } from "../routes/onboarding/onboarding-page";

(
  globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }
).IS_REACT_ACT_ENVIRONMENT = true;

const setup = onboardingCopy("en");
const words = workspaceShellCopy("en").createWorkspace;
let root: Root | undefined;
let host: HTMLElement;

beforeEach(() => {
  h.refusal = null;
  h.check = { status: "free" };
  h.workspaces = [
    { id: "ws-old", name: "Archived", isPersonal: true, isArchived: true },
    { id: "ws-team", name: "A team", isPersonal: false, isArchived: false },
    { id: "ws-own", name: "An's space", isPersonal: true, isArchived: false },
  ];
  h.posts = [];
  h.puts = [];
  h.putFails = false;
  h.navigated = [];
});
afterEach(() => {
  act(() => root?.unmount());
  host.remove();
});

const button = (name: string) =>
  [...host.querySelectorAll("button")].find(
    (candidate) => candidate.textContent?.trim() === name,
  );
const alertText = () => host.querySelector('[role="alert"]')?.textContent ?? "";
const press = async (name: string) => {
  await act(async () => button(name)?.click());
};
const type = async (value: string) => {
  const input = host.querySelector<HTMLInputElement>("input");
  await act(async () => {
    Object.getOwnPropertyDescriptor(
      HTMLInputElement.prototype,
      "value",
    )?.set?.call(input, value);
    input?.dispatchEvent(new Event("input", { bubbles: true }));
  });
};

/** Looks again after each turn of the page until `look` holds. */
async function until(what: string, look: () => boolean) {
  for (let turn = 0; turn < 100; turn += 1) {
    if (look()) return;
    await act(() => new Promise<void>((next) => setTimeout(next, 20)));
  }
  throw new Error(`Never: ${what}`);
}

/** Opens the setup, names the company, waits for the address to be free, and answers Continue with `refusal`. */
async function continueWith(
  refusal: unknown,
  checkAfter?: typeof h.check,
): Promise<void> {
  host = document.createElement("div");
  document.body.append(host);
  root = createRoot(host);
  await act(async () => {
    root?.render(
      <I18nProvider catalogs={webCatalogs} initialLocale="en">
        <QueryClientProvider client={new QueryClient()}>
          <OnboardingPage />
        </QueryClientProvider>
      </I18nProvider>,
    );
  });
  await until("the form", () => host.querySelector("input") !== null);
  await type("Sao Mai");
  await until(
    "the address is free",
    () => button(setup.frame.next)?.getAttribute("aria-disabled") === null,
  );
  h.refusal = refusal;
  if (checkAfter) h.check = checkAfter;
  await press(setup.frame.next);
  await until("an answer", () => button(setup.frame.saving) === undefined);
  expect(h.posts).toHaveLength(1);
}

const planLimit = {
  status: 422,
  details: {
    errorCode: "workspaces.workspace.plan-limit",
    planReason: "limit_reached",
  },
};
const rule = (ruleCode: string, planReason?: string) => ({
  status: 422,
  details: { errorCode: "business_rule.violation", ruleCode, planReason },
});

describe("Company setup: why the workspace was not created", () => {
  it.each([
    ["no room for another workspace", planLimit, words.planLimitTitle],
    [
      "no free member seat",
      rule("Workspaces_Member_SeatUnavailable", "limit_reached"),
      words.seatLimitTitle,
    ],
    [
      "an overdue payment",
      rule("Workspaces_Member_SeatsOnHold", "on_hold"),
      words.seatsOnHoldTitle,
    ],
  ])("names the plan for %s, never the address", async (_, refusal, title) => {
    await continueWith(refusal, { status: "taken", suggestion: "sao-mai-2" });

    expect(alertText()).toContain(title);
    expect(host.textContent).not.toContain("sao-mai-2");
    expect(host.textContent).not.toContain(setup.workspace.footTaken);
    // Trying again stays possible: the plan may have changed meanwhile.
    expect(button(setup.frame.next)?.disabled).toBe(false);
  });

  it("goes on in the personal workspace, and keeps what was typed", async () => {
    await continueWith(planLimit);
    await type("Sao Mai Food");
    await press("Go on in An's space");

    expect(h.navigated).toEqual([
      { to: "/workspaces/$workspaceId", params: { workspaceId: "ws-own" } },
    ]);
    expect(JSON.stringify(h.puts[0]?.body)).toContain("Sao Mai Food");
    expect(h.posts).toHaveLength(1);
  });

  it("shows the way to the plans, also when the draft cannot be kept", async () => {
    await continueWith(planLimit);
    h.putFails = true;
    await press(words.planLimitAction);

    expect(h.puts).toHaveLength(1);
    expect(h.navigated).toEqual([
      {
        to: "/workspaces/$workspaceId/billing",
        params: { workspaceId: "ws-own" },
      },
    ]);
  });

  it.each([
    ["has none", []],
    ["cannot read them", new Error("offline")],
  ])("still says why when the person %s to go on in", async (_, workspaces) => {
    h.workspaces = workspaces;
    await continueWith(planLimit);

    expect(alertText()).toContain(words.planLimitTitle);
    expect(button(words.planLimitAction)).toBeUndefined();
    expect(host.textContent).not.toContain("Go on in");
  });

  it("offers another address when this one was taken meanwhile", async () => {
    await continueWith(
      {
        status: 409,
        details: { errorCode: "workspaces.workspace.slug-taken" },
      },
      { status: "taken", suggestion: "sao-mai-2" },
    );

    expect(host.textContent).toContain("sao-mai-2");
    expect(host.textContent).toContain(setup.workspace.footTaken);
  });

  it("says that the address is not valid when the server refuses its form", async () => {
    await continueWith(rule("Workspaces_Workspace_SlugReserved"), {
      status: "invalid",
    });

    expect(host.textContent).toContain(setup.workspace.footInvalid);
  });

  it.each([
    [
      "Billing cannot answer",
      { status: 503, details: { errorCode: "billing.unavailable" } },
      words.errorBillingUnavailable,
    ],
    [
      "the person may not create one",
      { status: 403, kind: "forbidden", details: {} },
      words.errorForbidden,
    ],
    [
      "another request got in between",
      { status: 409, details: { errorCode: "conflict" } },
      words.error,
    ],
  ])("says so when %s, and blames no address", async (_, refusal, text) => {
    await continueWith(refusal);

    expect(alertText()).toBe(text);
    expect(host.textContent).not.toContain(setup.workspace.footTaken);
  });

  it("asks for the confirmation only when the email is the reason", async () => {
    await continueWith({
      status: 403,
      kind: "forbidden",
      details: { errorCode: "auth.email_not_confirmed" },
    });

    expect(alertText()).toContain(setup.frame.emailNotConfirmed);
  });

  it("goes to the next step when the workspace is made", async () => {
    await continueWith(null);

    expect(host.textContent).toContain(setup.departments.title);
    expect(host.querySelector('[role="alert"]')).toBeNull();
  });
});

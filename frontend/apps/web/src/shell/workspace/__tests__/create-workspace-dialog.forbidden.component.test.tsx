import { act } from "react";
import { createRoot, type Root } from "react-dom/client";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { I18nProvider } from "@notrelix/i18n";

// An Account Member may not create a workspace (UC-GOV-B02): the producer answers 403 and the dialog says why.
const h = vi.hoisted(() => ({
  mutation: {
    isError: true,
    isPending: false,
    error: { status: 403, kind: "forbidden", details: {} } as unknown,
    mutate: undefined as unknown as ReturnType<typeof vi.fn>,
    reset: undefined as unknown as ReturnType<typeof vi.fn>,
  },
}));

vi.mock("@notrelix/features-workspace/web", async (importOriginal) => ({
  ...(await importOriginal<
    typeof import("@notrelix/features-workspace/web")
  >()),
  createUseCreateWorkspace: () => () => h.mutation,
}));
vi.mock("@notrelix/runtime-web", () => ({
  useAppRuntime: () => ({ api: { api: {}, endpoints: {} } }),
}));

import { workspaceShellCopy } from "@notrelix/features-workspace/web";
import { CreateWorkspaceDialog } from "../create-workspace-dialog";

(
  globalThis as typeof globalThis & { IS_REACT_ACT_ENVIRONMENT?: boolean }
).IS_REACT_ACT_ENVIRONMENT = true;

const copy = workspaceShellCopy("en");
let root: Root | null = null;
let host: HTMLDivElement | null = null;
const onCreated = vi.fn();

beforeEach(() => {
  h.mutation.mutate = vi.fn();
  h.mutation.reset = vi.fn();
  h.mutation.error = { status: 403, kind: "forbidden", details: {} };
  onCreated.mockReset();
});
afterEach(() => {
  act(() => root?.unmount());
  host?.remove();
  root = null;
});

async function mount(onOpenBilling?: () => void) {
  host = document.createElement("div");
  document.body.append(host);
  root = createRoot(host);
  await act(async () => {
    root!.render(
      <I18nProvider catalogs={[]} initialLocale="en">
        <CreateWorkspaceDialog
          copy={copy}
          open
          onOpenChange={vi.fn()}
          onCreated={onCreated}
          onOpenBilling={onOpenBilling}
        />
      </I18nProvider>,
    );
  });
}

describe("CreateWorkspaceDialog when the account refuses the create", () => {
  it("names the refusal and tells the person who can do it, and creates nothing", async () => {
    await mount();

    const alert = document.body.querySelector('[role="alert"]');
    expect(alert?.textContent).toBe(copy.createWorkspace.errorForbidden);
    expect(alert?.textContent).toContain("Ask an account owner");
    expect(onCreated).not.toHaveBeenCalled();
  });

  it("keeps the unconfirmed-email 403 in its own words, not the role refusal", async () => {
    h.mutation.error = {
      status: 403,
      kind: "forbidden",
      details: { errorCode: "auth.email_not_confirmed" },
    };
    await mount();

    expect(document.body.querySelector('[role="alert"]')?.textContent).toBe(
      copy.createWorkspace.errorEmailNotConfirmed,
    );
  });

  it("shows the plan-limited state with a way to the plans, and blocks another try", async () => {
    h.mutation.error = {
      status: 422,
      kind: "unknown",
      details: { errorCode: "workspaces.workspace.plan-limit" },
    };
    const onOpenBilling = vi.fn();
    await mount(onOpenBilling);

    const alert = document.body.querySelector('[role="alert"]');
    expect(alert?.textContent).toContain(copy.createWorkspace.planLimitTitle);
    const action = [...document.body.querySelectorAll("button")].find(
      (b) => b.textContent === copy.createWorkspace.planLimitAction,
    );
    await act(async () => action?.click());
    expect(onOpenBilling).toHaveBeenCalledTimes(1);
    const submit = [...document.body.querySelectorAll("button")].find(
      (b) => b.textContent === copy.createWorkspace.submit,
    );
    expect(submit?.hasAttribute("disabled")).toBe(true);
  });

  it.each([
    [
      "Workspaces_Member_SeatUnavailable",
      "limit_reached",
      copy.createWorkspace.seatLimitTitle,
      copy.createWorkspace.seatLimitDescription,
    ],
    [
      "Workspaces_Member_SeatsOnHold",
      "on_hold",
      copy.createWorkspace.seatsOnHoldTitle,
      copy.createWorkspace.seatsOnHoldDescription,
    ],
  ])(
    "says why the creator can take no seat (%s) and who can change it",
    async (ruleCode, planReason, title, description) => {
      h.mutation.error = {
        status: 400,
        kind: "validation",
        details: { errorCode: "business_rule.violation", ruleCode, planReason },
      };
      await mount(vi.fn());

      const alert = document.body.querySelector('[role="alert"]');
      expect(alert?.textContent).toContain(title);
      expect(alert?.textContent).toContain(description);
      expect(description).toContain("An account owner can");
      expect(onCreated).not.toHaveBeenCalled();
    },
  );

  it("says nothing was created when Billing cannot answer", async () => {
    h.mutation.error = {
      status: 503,
      kind: "unknown",
      details: { errorCode: "billing.unavailable" },
    };
    await mount();

    expect(document.body.querySelector('[role="alert"]')?.textContent).toBe(
      copy.createWorkspace.errorBillingUnavailable,
    );
  });
});

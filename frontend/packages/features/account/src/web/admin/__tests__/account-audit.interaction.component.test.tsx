import { describe, expect, it, vi } from "vitest";
import { fireEvent, renderPureUi, screen, within } from "@notrelix/testing";

import type {
  AccountAdminOverview,
  AccountAuditEntry,
} from "../../../core/types/account";
import { accountAdminCopy } from "../account-admin.copy";
import {
  AccountAuditSurface,
  type AccountAuditState,
  type AccountAuditSurfaceProps,
} from "../account-audit-surface";

const LOCALES = ["vi", "en"] as const;

const overview: AccountAdminOverview = {
  account: { id: "acc-1", name: "Minh An", myRole: "Owner", people: 142 },
  workspaces: [{ id: "ws-1", name: "Minh An Group", memberCount: 98 }],
  roles: { builtIn: 4, customActive: 4, archived: 1 },
  plan: { name: "Business", customRoles: true },
  activity: [],
};

const entries: AccountAuditEntry[] = [
  {
    source: "account",
    id: "c-2",
    kind: "SsoRequirementChanged",
    actorName: "Trịnh Quốc Hưng",
    summary: "On",
    occurredAt: "2026-11-28T02:14:00Z",
  },
  {
    source: "role",
    id: "r-1",
    kind: "Assigned",
    actorName: "Lê Thu",
    roleName: "Kế toán viên",
    workspaceId: "ws-1",
    subjectName: "Phạm An",
    occurredAt: "2026-11-27T08:30:00Z",
  },
  {
    source: "account",
    id: "c-1",
    kind: "AccountRenamed",
    actorName: null,
    summary: "Minh An Group → Minh An",
    occurredAt: "2026-11-26T08:31:00Z",
  },
];

function ready(
  rest: Partial<Extract<AccountAuditState, { status: "ready" }>> = {},
): AccountAuditState {
  return {
    status: "ready",
    entries,
    hasMore: false,
    isFetchingMore: false,
    isMoreError: false,
    ...rest,
  };
}

function renderAudit(
  locale: (typeof LOCALES)[number],
  state: AccountAuditState,
  rest: Partial<AccountAuditSurfaceProps> = {},
) {
  const props: AccountAuditSurfaceProps = {
    copy: accountAdminCopy(locale),
    state,
    overview,
    links: {
      overview: "/w/admin",
      workspaces: "/w/account/workspaces",
      billing: "/w/billing",
    },
    area: "all",
    window: "all",
    formatTime: () => "28/11 · 09:14",
    onArea: vi.fn(),
    onWindow: vi.fn(),
    onMore: vi.fn(),
    onRetry: vi.fn(),
    onHome: vi.fn(),
    onNavigate: vi.fn(),
    ...rest,
  };
  const view = renderPureUi(<AccountAuditSurface {...props} />);
  return { props, view, copy: props.copy };
}

function openMenu(trigger: HTMLElement) {
  fireEvent.pointerDown(trigger, { button: 0, ctrlKey: false });
  if (trigger.getAttribute("aria-expanded") !== "true")
    fireEvent.keyDown(trigger, { key: "Enter" });
}

describe("the Account audit log", () => {
  it("lists every change with its time, who made it and its area", () => {
    for (const locale of LOCALES) {
      const { view, copy } = renderAudit(locale, ready());
      const a = copy.audit;
      const nav = screen.getByRole("navigation", { name: copy.navLabel });
      expect(
        within(nav).getByText(copy.nav.audit).closest("[aria-current]"),
      ).toBeTruthy();
      expect(
        screen.getByRole("heading", { level: 2, name: a.title }),
      ).toBeTruthy();

      const rows = within(
        screen.getByRole("list", { name: a.listLabel }),
      ).getAllByRole("listitem");
      expect(rows).toHaveLength(3);
      expect(within(rows[0]!).getByText(a.areas.security)).toBeTruthy();
      expect(within(rows[0]!).getByText(a.on)).toBeTruthy();
      expect(within(rows[0]!).getByText("Trịnh Quốc Hưng")).toBeTruthy();
      expect(within(rows[1]!).getByText(a.areas.roles)).toBeTruthy();
      expect(within(rows[1]!).getByText("Kế toán viên")).toBeTruthy();
      expect(
        within(rows[1]!).getByText(
          a.inWorkspace.replace("{{workspace}}", "Minh An Group"),
        ),
      ).toBeTruthy();
      expect(within(rows[2]!).getByText(a.areas.account)).toBeTruthy();
      expect(within(rows[2]!).getByText(a.leftAccount)).toBeTruthy();
      expect(
        within(rows[2]!).getByText("Minh An Group → Minh An"),
      ).toBeTruthy();
      expect(screen.queryByRole("button", { name: a.more })).toBeNull();
      view.unmount();
    }
  });

  it("narrows by area and time from the filter menus", () => {
    const { props, copy } = renderAudit("vi", ready());
    const a = copy.audit;
    openMenu(screen.getByRole("button", { name: new RegExp(a.area) }));
    fireEvent.click(
      screen.getByRole("menuitemradio", { name: new RegExp(a.areas.security) }),
    );
    expect(props.onArea).toHaveBeenCalledWith("security");

    openMenu(screen.getByRole("button", { name: new RegExp(a.time) }));
    fireEvent.click(
      screen.getByRole("menuitemradio", { name: a.windows["30d"] }),
    );
    expect(props.onWindow).toHaveBeenCalledWith("30d");
  });

  it("loads older entries on request and says when they fail", () => {
    const { props, copy, view } = renderAudit("vi", ready({ hasMore: true }));
    fireEvent.click(screen.getByRole("button", { name: copy.audit.more }));
    expect(props.onMore).toHaveBeenCalledTimes(1);
    view.unmount();

    renderAudit("vi", ready({ hasMore: true, isMoreError: true }));
    expect(screen.getByRole("alert").textContent).toBe(copy.audit.moreError);
  });

  it("offers to clear the filters when nothing matches them", () => {
    const { props, copy } = renderAudit("vi", ready({ entries: [] }), {
      area: "roles",
      window: "7d",
    });
    expect(screen.getByText(copy.audit.emptyFilteredTitle)).toBeTruthy();
    fireEvent.click(screen.getByRole("button", { name: copy.audit.clear }));
    expect(props.onArea).toHaveBeenCalledWith("all");
    expect(props.onWindow).toHaveBeenCalledWith("all");
  });

  it("says the log is empty without a clear button when no filter is set", () => {
    const { copy } = renderAudit("en", ready({ entries: [] }));
    expect(screen.getByText(copy.audit.emptyTitle)).toBeTruthy();
    expect(screen.queryByRole("button", { name: copy.audit.clear })).toBeNull();
  });

  it("shows placeholder rows with the filters locked while loading", () => {
    const { copy } = renderAudit("vi", { status: "loading" });
    expect(screen.getByRole("status").textContent).toBe(copy.audit.loading);
    expect(
      (
        screen.getByRole("button", {
          name: new RegExp(copy.audit.area),
        }) as HTMLButtonElement
      ).disabled,
    ).toBe(true);
  });

  it("offers a retry when the log cannot load", () => {
    const { props, copy } = renderAudit("vi", { status: "error" });
    expect(
      within(screen.getByRole("alert")).getByText(copy.audit.errorTitle),
    ).toBeTruthy();
    fireEvent.click(screen.getByRole("button", { name: copy.audit.retry }));
    expect(props.onRetry).toHaveBeenCalledTimes(1);
  });

  it("turns away someone who does not administer the Account", () => {
    const { props, copy } = renderAudit("vi", { status: "forbidden" });
    expect(screen.queryByRole("list")).toBeNull();
    fireEvent.click(screen.getByRole("button", { name: copy.forbidden.home }));
    expect(props.onHome).toHaveBeenCalledTimes(1);
  });
});

describe("Billing entries of the account audit", () => {
  it.each(LOCALES)(
    "names a change the payment provider made (%s)",
    (locale) => {
      renderAudit(
        locale,
        ready({
          entries: [
            {
              source: "account",
              id: "b-1",
              kind: "BillingSubscriptionChanged",
              actorName: null,
              actorSource: "PaymentProvider",
              summary: "Plan changed from Free to Pro.",
              occurredAt: "2026-12-30T08:30:00Z",
            },
          ],
        }),
      );

      const audit = accountAdminCopy(locale).audit;
      expect(screen.getByText(audit.actorSources.PaymentProvider)).toBeTruthy();
      expect(
        screen.getByText(audit.changes.BillingSubscriptionChanged),
      ).toBeTruthy();
      expect(screen.getByText("Plan changed from Free to Pro.")).toBeTruthy();
    },
  );
});

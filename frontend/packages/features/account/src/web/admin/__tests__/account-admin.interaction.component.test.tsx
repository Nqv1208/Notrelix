import { describe, expect, it, vi } from "vitest";
import { fireEvent, renderPureUi, screen, within } from "@notrelix/testing";

import type { AccountAdminOverview } from "../../../core/types/account";
import { accountAdminCopy } from "../account-admin.copy";
import {
  AccountAdminSurface,
  type AccountAdminState,
  type AccountAdminSurfaceProps,
} from "../account-admin-surface";

const LOCALES = ["vi", "en"] as const;

const overview = (
  myRole: "Owner" | "Admin",
  plan: AccountAdminOverview["plan"] = { name: "Business", customRoles: true },
): AccountAdminOverview => ({
  account: { id: "acc-1", name: "Minh An", myRole, people: 142 },
  workspaces: [
    { id: "ws-1", name: "Minh An Group", memberCount: 98 },
    { id: "ws-2", name: "Minh An Logistics", memberCount: 1 },
  ],
  roles: { builtIn: 4, customActive: 4, archived: 1 },
  plan,
  activity: [
    {
      id: "a-2",
      kind: "Assigned",
      actorName: "Trịnh Quốc Hưng",
      roleName: "Kế toán viên",
      workspaceId: "ws-1",
      subjectName: "Lê Thu",
      occurredAt: "2026-11-28T02:14:00Z",
    },
    {
      id: "a-1",
      kind: "Created",
      actorName: null,
      roleName: "Đối tác ngoài",
      workspaceId: null,
      subjectName: null,
      occurredAt: "2026-11-27T08:30:00Z",
    },
  ],
});

function renderAdmin(
  locale: (typeof LOCALES)[number],
  state: AccountAdminState,
) {
  const props: AccountAdminSurfaceProps = {
    copy: accountAdminCopy(locale),
    state,
    links: { workspaces: "/w/account/workspaces", billing: "/w/billing" },
    formatDay: () => "28/11",
    formatTime: () => "28/11 · 09:14",
    onRetry: vi.fn(),
    onHome: vi.fn(),
    onNavigate: vi.fn(),
  };
  const view = renderPureUi(<AccountAdminSurface {...props} />);
  return { props, view, copy: props.copy };
}

describe("AccountAdminSurface (UC-ACC-H01)", () => {
  it("FUI[account.admin:owner] shows the Account, its four cards and the newest role changes", () => {
    for (const locale of LOCALES) {
      const { props, view, copy } = renderAdmin(locale, {
        status: "ready",
        overview: overview("Owner"),
      });
      expect(
        screen.getByRole("heading", { level: 1, name: copy.title }),
      ).toBeTruthy();
      expect(screen.getByText(/Minh An · 2 workspace/)).toBeTruthy();

      const nav = screen.getByRole("navigation", { name: copy.navLabel });
      expect(
        within(nav).getByText(copy.nav.overview).closest("[aria-current]"),
      ).toBeTruthy();

      const workspaces = screen.getByRole("region", {
        name: copy.cards.workspaces,
      });
      expect(within(workspaces).getByText("Minh An Group")).toBeTruthy();
      fireEvent.click(
        within(workspaces).getByRole("link", {
          name: copy.cards.openWorkspaces,
        }),
      );
      expect(props.onNavigate).toHaveBeenCalledWith("/w/account/workspaces");

      const roles = screen.getByRole("region", { name: copy.cards.roles });
      expect(within(roles).getByText("8")).toBeTruthy();

      const billing = screen.getByRole("region", { name: copy.cards.billing });
      expect(within(billing).getByText("Business")).toBeTruthy();
      expect(billing.getAttribute("data-locked")).toBeNull();

      const activity = screen.getByRole("region", {
        name: copy.activity.title,
      });
      const rows = within(activity).getAllByRole("listitem");
      expect(rows).toHaveLength(2);
      expect(rows[0]?.textContent).toContain("Lê Thu");
      expect(rows[0]?.textContent).toContain("Minh An Group");
      expect(rows[1]?.textContent).toContain(copy.activity.someone);
      expect(within(rows[0]!).getByText("Trịnh Quốc Hưng").tagName).toBe("B");
      view.unmount();
    }
  });

  it("FUI[account.admin:admin] locks the plan card for an Account Admin", () => {
    for (const locale of LOCALES) {
      const { view, copy } = renderAdmin(locale, {
        status: "ready",
        overview: overview("Admin", null),
      });
      const billing = screen.getByRole("region", { name: copy.cards.billing });
      expect(billing.getAttribute("data-locked")).toBe("true");
      expect(within(billing).getByText(copy.cards.locked)).toBeTruthy();
      expect(within(billing).queryByRole("link")).toBeNull();
      const nav = screen.getByRole("navigation", { name: copy.navLabel });
      expect(
        within(nav).queryByRole("link", { name: copy.nav.billing }),
      ).toBeNull();
      expect(
        screen.getByText(/Quản trị tài khoản: gói|Account Admin: only/),
      ).toBeTruthy();
      view.unmount();
    }
  });

  it("FUI[account.admin:loading] says it is loading and shows no numbers", () => {
    for (const locale of LOCALES) {
      const { view, copy } = renderAdmin(locale, { status: "loading" });
      expect(screen.getByRole("status").textContent).toBe(
        copy.overview.loading,
      );
      expect(
        screen.queryByRole("region", { name: copy.cards.roles }),
      ).toBeNull();
      view.unmount();
    }
  });

  it("FUI[account.admin:error] drops earlier numbers and retries", () => {
    for (const locale of LOCALES) {
      const { props, view, copy } = renderAdmin(locale, {
        status: "error",
        accountName: "Minh An",
      });
      const alert = screen.getByRole("alert");
      expect(alert.textContent).toContain(copy.overview.errorTitle);
      expect(
        screen.queryByRole("region", { name: copy.cards.roles }),
      ).toBeNull();
      fireEvent.click(
        within(alert).getByRole("button", { name: copy.overview.retry }),
      );
      expect(props.onRetry).toHaveBeenCalledTimes(1);
      view.unmount();
    }
  });

  it("FUI[account.admin:forbidden] turns away anyone without an Account role", () => {
    for (const locale of LOCALES) {
      const { props, view, copy } = renderAdmin(locale, {
        status: "forbidden",
      });
      expect(
        screen.getByRole("heading", { name: copy.forbidden.title }),
      ).toBeTruthy();
      expect(screen.queryByRole("navigation")).toBeNull();
      fireEvent.click(
        screen.getByRole("button", { name: copy.forbidden.home }),
      );
      expect(props.onHome).toHaveBeenCalledTimes(1);
      view.unmount();
    }
  });
});

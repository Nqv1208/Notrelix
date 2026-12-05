import { describe, expect, it, vi } from "vitest";
import { fireEvent, renderPureUi, screen, within } from "@notrelix/testing";

import { parseCustomRoles, parsePermissionCatalog } from "../../../core/roles";
import type { AccountAdminOverview } from "../../../core/types/account";
import { accountAdminCopy } from "../account-admin.copy";
import {
  AccountRolesSurface,
  type AccountRolesState,
  type AccountRolesSurfaceProps,
} from "../account-roles-surface";

const LOCALES = ["vi", "en"] as const;

const overview: AccountAdminOverview = {
  account: { id: "acc-1", name: "Minh An", myRole: "Owner", people: 142 },
  workspaces: [
    { id: "ws-1", name: "Minh An Group", memberCount: 98 },
    { id: "ws-2", name: "Kế toán", memberCount: 30 },
    { id: "ws-3", name: "Marketing", memberCount: 14 },
  ],
  roles: { builtIn: 4, customActive: 2, archived: 1 },
  plan: { name: "Enterprise", customRoles: true },
  activity: [],
};

const roles = parseCustomRoles({
  roles: [
    {
      id: "r-1",
      name: "Kiểm toán nội bộ",
      description: "Đọc mọi thứ ở board mở.",
      baseRole: "Member",
      status: "Active",
      addedActions: ["ReadAudit"],
      removedActions: ["CreateBoard"],
      memberCount: 3,
    },
    {
      id: "r-2",
      name: "Khách đối tác",
      baseRole: "Guest",
      status: "Active",
      removedActions: ["ChatSearch"],
      memberCount: 0,
    },
    {
      id: "r-3",
      name: "Trưởng nhóm dự án",
      baseRole: "Member",
      status: "Archived",
      addedActions: ["ManageTeams"],
    },
  ],
});

const catalog = parsePermissionCatalog({
  actions: [
    {
      action: "ReadAudit",
      area: "audit",
      baseline: {
        owner: "allow",
        admin: "allow",
        member: "deny",
        guest: "deny",
      },
    },
    {
      action: "CreateBoard",
      area: "boards",
      baseline: {
        owner: "allow",
        admin: "allow",
        member: "allow",
        guest: "deny",
      },
    },
    {
      action: "ViewBoard",
      area: "boards",
      baseline: {
        owner: "allow",
        admin: "level",
        member: "level",
        guest: "level",
      },
    },
  ],
});

const words = {
  action: (action: string) => `word:${action}`,
  area: (area: string) => `area:${area}`,
};

function renderRoles(
  locale: (typeof LOCALES)[number],
  state: AccountRolesState,
  rest: Partial<AccountRolesSurfaceProps> = {},
) {
  const props: AccountRolesSurfaceProps = {
    copy: accountAdminCopy(locale),
    state,
    overview,
    links: {
      overview: "/w/admin",
      workspaces: "/w/account/workspaces",
      billing: "/w/billing",
      roles: "/w/admin/roles",
      audit: "/w/admin/audit",
    },
    words,
    onRetry: vi.fn(),
    onHome: vi.fn(),
    onNavigate: vi.fn(),
    ...rest,
  };
  const view = renderPureUi(<AccountRolesSurface {...props} />);
  return { props, view, copy: props.copy };
}

describe("the Account roles page", () => {
  it("lists the built-in roles read-only and the custom roles in use", () => {
    for (const locale of LOCALES) {
      const { view, copy } = renderRoles(locale, {
        status: "ready",
        roles,
        catalog,
      });
      const r = copy.roles;
      const nav = screen.getByRole("navigation", { name: copy.navLabel });
      expect(
        within(nav).getByText(copy.nav.roles).closest("[aria-current]"),
      ).toBeTruthy();

      const builtIn = within(
        screen.getByRole("list", { name: r.builtInHeading }),
      ).getAllByRole("listitem");
      expect(
        builtIn.map(
          (row) => within(row).getByText(/./, { selector: "b" }).textContent,
        ),
      ).toEqual([
        r.builtIn.Owner.name,
        r.builtIn.Admin.name,
        r.builtIn.Member.name,
        r.builtIn.Guest.name,
      ]);
      expect(
        within(builtIn[0]!).getByText(
          r.inWorkspaces_other.replace("{{count}}", "3"),
        ),
      ).toBeTruthy();

      const custom = within(
        screen.getByRole("list", { name: r.customHeading }),
      ).getAllByRole("listitem");
      expect(custom).toHaveLength(2);
      expect(within(custom[0]!).getByText("Kiểm toán nội bộ")).toBeTruthy();
      expect(
        within(custom[0]!).getByText(r.added.replace("{{count}}", "1")),
      ).toBeTruthy();
      expect(
        within(custom[0]!).getByText(r.removed.replace("{{count}}", "1")),
      ).toBeTruthy();
      expect(within(custom[1]!).getByText(r.nobody)).toBeTruthy();
      view.unmount();
    }
  });

  it("shows archived roles on their own tab", () => {
    const { copy } = renderRoles("vi", { status: "ready", roles, catalog });
    const r = copy.roles;
    const archivedTab = screen.getByRole("button", {
      name: `${r.tabArchived} 1`,
    });
    expect(archivedTab.getAttribute("aria-pressed")).toBe("false");

    fireEvent.click(archivedTab);

    expect(archivedTab.getAttribute("aria-pressed")).toBe("true");
    const rows = within(
      screen.getByRole("list", { name: r.customHeading }),
    ).getAllByRole("listitem");
    expect(rows).toHaveLength(1);
    expect(within(rows[0]!).getByText("Trưởng nhóm dự án")).toBeTruthy();
    expect(within(rows[0]!).getByText(r.archived)).toBeTruthy();
    expect(screen.getByText(r.noteArchived)).toBeTruthy();
  });

  it("opens a built-in role's permissions in a side sheet", () => {
    const { copy } = renderRoles("en", { status: "ready", roles, catalog });
    const r = copy.roles;

    fireEvent.click(
      screen.getByRole("button", {
        name: `${r.viewPermissions}: ${r.builtIn.Member.name}`,
      }),
    );

    const sheet = screen.getByRole("dialog", {
      name: r.sheetTitle.replace("{{role}}", r.builtIn.Member.name),
    });
    const audit = within(sheet).getByRole("region", { name: "area:audit" });
    expect(within(audit).getByText("word:ReadAudit")).toBeTruthy();
    expect(within(audit).getByText(r.cells.deny)).toBeTruthy();
    const boards = within(sheet).getByRole("region", { name: "area:boards" });
    expect(within(boards).getByText(r.cells.allow)).toBeTruthy();
    expect(within(boards).getByText(r.cells.level)).toBeTruthy();
  });

  it("marks what a custom role changes from its base role", () => {
    const { copy } = renderRoles("en", { status: "ready", roles, catalog });
    const r = copy.roles;

    fireEvent.click(
      screen.getByRole("button", {
        name: `${r.viewPermissions}: Kiểm toán nội bộ`,
      }),
    );

    const sheet = screen.getByRole("dialog");
    const changed = r.changedFromBase.replace(
      "{{base}}",
      r.builtIn.Member.name,
    );
    expect(within(sheet).getAllByText(changed)).toHaveLength(2);
    expect(
      within(
        within(sheet).getByRole("region", { name: "area:audit" }),
      ).getByText(r.cells.allow),
    ).toBeTruthy();
  });

  it("offers the built-in permissions when there is no custom role", () => {
    const { copy } = renderRoles("vi", { status: "ready", roles: [], catalog });
    const r = copy.roles;
    expect(screen.getByText(r.emptyTitle)).toBeTruthy();

    fireEvent.click(screen.getByRole("button", { name: r.emptyViewBuiltIn }));

    expect(
      screen.getByRole("dialog", {
        name: r.sheetTitle.replace("{{role}}", r.builtIn.Member.name),
      }),
    ).toBeTruthy();
  });

  it("explains the Enterprise plan to an Owner whose plan has no custom roles", () => {
    const onNavigate = vi.fn();
    const { copy } = renderRoles(
      "vi",
      { status: "ready", roles: [], catalog },
      {
        overview: {
          ...overview,
          plan: { name: "Business", customRoles: false },
        },
        onNavigate,
      },
    );
    const gate = copy.roles.plan;
    expect(screen.getByRole("heading", { name: gate.title })).toBeTruthy();
    expect(screen.queryByText(copy.roles.emptyTitle)).toBeNull();

    fireEvent.click(screen.getByRole("link", { name: gate.compare }));

    expect(onNavigate).toHaveBeenCalledWith("/w/billing");
  });

  it("freezes the custom roles after a downgrade: in effect, nothing can change", () => {
    const onArchive = vi.fn();
    const { copy } = renderRoles(
      "vi",
      { status: "ready", roles, catalog },
      {
        overview: {
          ...overview,
          plan: { name: "Business", customRoles: false },
        },
        editing: {
          newHref: "/w/admin/roles/new",
          roleHref: (id) => `/w/admin/roles/${id}`,
          onArchive,
        },
      },
    );
    const frozen = copy.roles.frozen;
    expect(screen.getByRole("status").textContent).toContain(
      "Gói hiện tại là Business",
    );
    expect(screen.getByText(frozen.heading)).toBeTruthy();
    expect(screen.getAllByText(frozen.status).length).toBeGreaterThan(0);
    const create = screen.getByRole("button", { name: copy.roles.create });
    expect((create as HTMLButtonElement).disabled).toBe(true);
    for (const button of screen.getAllByRole("button", {
      name: new RegExp(`^${copy.archive.editRole}:`),
    }))
      expect((button as HTMLButtonElement).disabled).toBe(true);
    expect(screen.queryByRole("link", { name: copy.roles.create })).toBeNull();
    expect(screen.getByText(frozen.note)).toBeTruthy();
    expect(screen.getByRole("link", { name: frozen.compare })).toBeTruthy();
  });

  it("does not offer an upgrade to an Admin", () => {
    renderRoles(
      "vi",
      { status: "ready", roles: [], catalog },
      {
        overview: {
          ...overview,
          account: { ...overview.account, myRole: "Admin" },
          plan: { name: "Business", customRoles: false },
        },
      },
    );
    const gate = accountAdminCopy("vi").roles.plan;
    expect(screen.getByRole("heading", { name: gate.title })).toBeTruthy();
    expect(screen.queryByRole("link", { name: gate.compare })).toBeNull();
  });

  it("retries after a failed load and turns people without access away", () => {
    const onRetry = vi.fn();
    const { view, copy } = renderRoles("vi", { status: "error" }, { onRetry });
    fireEvent.click(
      within(screen.getByRole("alert")).getByRole("button", {
        name: copy.roles.retry,
      }),
    );
    expect(onRetry).toHaveBeenCalledTimes(1);
    view.unmount();

    const onHome = vi.fn();
    renderRoles("vi", { status: "forbidden" }, { onHome });
    fireEvent.click(screen.getByRole("button", { name: copy.forbidden.home }));
    expect(onHome).toHaveBeenCalledTimes(1);
  });

  it("keeps the page busy while roles load", () => {
    const { copy } = renderRoles("en", { status: "loading" });
    expect(screen.getByRole("status").textContent).toBe(copy.roles.loading);
    expect(
      screen.queryByRole("button", {
        name: `${copy.roles.viewPermissions}: ${copy.roles.builtIn.Owner.name}`,
      }),
    ).toBeNull();
  });
});

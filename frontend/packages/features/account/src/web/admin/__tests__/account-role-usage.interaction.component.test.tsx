import { describe, expect, it, vi } from "vitest";
import { fireEvent, renderPureUi, screen, within } from "@notrelix/testing";

import { parseRoleUsage } from "../../../core/roles";
import type { AccountAdminOverview } from "../../../core/types/account";
import { accountAdminCopy } from "../account-admin.copy";
import { RoleUsagePanel } from "../account-role-usage-panel";

const overview: AccountAdminOverview = {
  account: { id: "acc-1", name: "Minh An", myRole: "Owner", people: 142 },
  workspaces: [
    { id: "ws-retail", name: "Minh An Bán lẻ", memberCount: 22 },
    { id: "ws-group", name: "Minh An Group", memberCount: 86 },
    { id: "ws-danang", name: "Minh An Đà Nẵng", memberCount: 34 },
  ],
  roles: { builtIn: 4, customActive: 1, archived: 0 },
  plan: { name: "Enterprise", customRoles: true },
  activity: [],
};

const usage = parseRoleUsage({
  roleId: "r-1",
  workspaces: [
    {
      workspaceId: "ws-group",
      holders: [
        { userId: "u-lan", name: "Phạm Thị Lan" },
        { userId: "u-dang", name: "Vũ Hải Đăng" },
      ],
    },
    { workspaceId: "ws-danang", holders: [{ userId: "u-h", name: " " }] },
    { workspaceId: null, holders: [] },
  ],
});

describe("parseRoleUsage", () => {
  it("drops rows without an id and blanks a missing name", () => {
    expect(usage.workspaces).toHaveLength(2);
    expect(usage.workspaces[1]?.holders[0]?.name).toBeNull();
  });
});

describe("RoleUsagePanel", () => {
  it("lists every workspace, busiest first, with who holds the role", () => {
    const onNavigate = vi.fn();
    const copy = accountAdminCopy("vi");
    renderPureUi(
      <RoleUsagePanel
        copy={copy}
        overview={overview}
        usage={usage}
        isError={false}
        onRetry={vi.fn()}
        membersHref={(id) => `/workspaces/${id}/members`}
        onNavigate={onNavigate}
      />,
    );

    const rows = screen.getAllByRole("listitem");
    const names = ["Minh An Group", "Minh An Đà Nẵng", "Minh An Bán lẻ"];
    names.forEach((name, i) => expect(rows[i]?.textContent).toContain(name));
    expect(rows[0]?.textContent).toContain("Phạm Thị Lan, Vũ Hải Đăng");
    expect(rows[1]?.textContent).toContain(copy.editor.usage.unnamed);
    expect(rows[2]?.textContent).toContain(copy.editor.usage.notHere);

    fireEvent.click(
      within(rows[2] as HTMLElement).getByRole("link", {
        name: "Mở thành viên của Minh An Bán lẻ",
      }),
    );
    expect(onNavigate).toHaveBeenCalledWith("/workspaces/ws-retail/members");
  });

  it("offers a retry when the holders could not be loaded", () => {
    const onRetry = vi.fn();
    renderPureUi(
      <RoleUsagePanel
        copy={accountAdminCopy("vi")}
        overview={overview}
        usage={null}
        isError
        onRetry={onRetry}
        membersHref={(id) => id}
        onNavigate={vi.fn()}
      />,
    );
    fireEvent.click(
      within(screen.getByRole("alert")).getByRole("button", {
        name: "Thử lại",
      }),
    );
    expect(onRetry).toHaveBeenCalledTimes(1);
  });
});

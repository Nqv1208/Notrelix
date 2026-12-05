import { describe, expect, it, vi } from "vitest";
import {
  fireEvent,
  renderPureUi,
  screen,
  waitFor,
  within,
} from "@notrelix/testing";

import { parseCustomRoles, parsePermissionCatalog } from "../../../core/roles";
import type { AccountAdminOverview } from "../../../core/types/account";
import { accountAdminCopy } from "../account-admin.copy";
import {
  AccountRoleEditorSurface,
  type AccountRoleEditorSurfaceProps,
  type RoleEditorState,
} from "../account-role-editor-surface";

const overview: AccountAdminOverview = {
  account: { id: "acc-1", name: "Minh An", myRole: "Owner", people: 142 },
  workspaces: [{ id: "ws-1", name: "Minh An Group", memberCount: 98 }],
  roles: { builtIn: 4, customActive: 1, archived: 0 },
  plan: { name: "Enterprise", customRoles: true },
  activity: [],
};

const catalog = parsePermissionCatalog({
  actions: [
    {
      action: "ReadAudit",
      area: "audit",
      canAdd: true,
      canRemove: true,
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
      canAdd: true,
      canRemove: true,
      baseline: {
        owner: "allow",
        admin: "allow",
        member: "allow",
        guest: "deny",
      },
    },
    {
      action: "UpdateItem",
      area: "boards",
      canAdd: false,
      canRemove: true,
      baseline: {
        owner: "allow",
        admin: "level",
        member: "level",
        guest: "level",
      },
    },
    {
      action: "ManageApiTokens",
      area: "security",
      locked: true,
      baseline: {
        owner: "allow",
        admin: "deny",
        member: "deny",
        guest: "deny",
      },
    },
  ],
});

const [audit] = parseCustomRoles({
  roles: [
    {
      id: "r-1",
      name: "Kiểm toán nội bộ",
      baseRole: "Member",
      status: "Active",
      addedActions: ["ReadAudit"],
      removedActions: [],
      version: 6,
      memberCount: 3,
    },
  ],
});
if (!audit) throw new Error("fixture");

const words = {
  action: (action: string) => `word:${action}`,
  area: (area: string) => `area:${area}`,
};

function renderEditor(
  state: RoleEditorState,
  rest: Partial<AccountRoleEditorSurfaceProps> = {},
) {
  const props: AccountRoleEditorSurfaceProps = {
    copy: accountAdminCopy("vi"),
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
    onSave: vi.fn().mockResolvedValue(undefined),
    ...rest,
  };
  const view = renderPureUi(<AccountRoleEditorSurface {...props} />);
  return { props, view, e: props.copy.editor };
}

const fresh: RoleEditorState = {
  status: "ready",
  roles: [audit],
  catalog,
  role: null,
};

describe("the role editor", () => {
  it("creates a role from a base role and one added action", async () => {
    const onSave = vi.fn().mockResolvedValue(undefined);
    const onNavigate = vi.fn();
    const { e } = renderEditor(fresh, { onSave, onNavigate });

    expect(screen.queryByRole("switch")).toBeNull();
    expect(screen.getByRole("status").textContent).toBe(e.barIncomplete);
    const create = screen.getByRole("button", { name: e.create });
    expect(create).toHaveProperty("disabled", true);

    fireEvent.change(screen.getByLabelText(e.name), {
      target: { value: "Kiểm soát chi phí" },
    });
    fireEvent.click(screen.getByRole("radio", { name: /Thành viên/ }));
    expect(screen.getByRole("status").textContent).toBe(
      e.barNoChanges.replace("{{base}}", "Thành viên"),
    );

    fireEvent.click(screen.getByRole("switch", { name: "word:ReadAudit" }));

    expect(screen.getByRole("status").textContent).toBe(
      "1 thay đổi so với Thành viên. Vai trò chưa có người dùng.",
    );
    fireEvent.click(create);

    await waitFor(() =>
      expect(onNavigate).toHaveBeenCalledWith("/w/admin/roles"),
    );
    expect(onSave).toHaveBeenCalledWith(
      {
        name: "Kiểm soát chi phí",
        description: "",
        baseRole: "Member",
        added: ["ReadAudit"],
        removed: [],
      },
      null,
      expect.any(String),
    );
  });

  it("explains the actions a role cannot change", () => {
    const { e } = renderEditor(fresh);
    fireEvent.click(screen.getByRole("radio", { name: /Khách/ }));
    fireEvent.click(screen.getByRole("button", { name: e.expandAll }));

    expect(screen.getByText(e.guestBandStrong)).toBeTruthy();
    expect(screen.getAllByText(e.status.guestCapped)).toHaveLength(2);
    expect(screen.getByText(e.status.ownerOnly)).toBeTruthy();
    // Decided on the board: a Guest base may still drop it.
    expect(
      screen.getByRole("switch", { name: "word:UpdateItem" }),
    ).toBeTruthy();
  });

  it("refuses a name that is taken or too long", () => {
    const { e } = renderEditor(fresh);
    const name = screen.getByLabelText(e.name);

    fireEvent.change(name, { target: { value: "kiểm toán NỘI BỘ" } });
    expect(
      screen.getByText(e.nameTaken.replace("{{name}}", "kiểm toán NỘI BỘ")),
    ).toBeTruthy();

    fireEvent.change(name, { target: { value: "x".repeat(78) } });
    expect(
      screen.getByText(
        e.nameTooLong.replace("{{max}}", "60").replace("{{count}}", "78"),
      ),
    ).toBeTruthy();
    expect(screen.getByText("78/60")).toBeTruthy();
  });

  it("asks before removing an action from people who hold the role", async () => {
    const onSave = vi.fn().mockResolvedValue(undefined);
    const { e } = renderEditor({ ...fresh, role: audit }, { onSave });
    expect(screen.getByRole("radio", { name: /Thành viên/ })).toHaveProperty(
      "disabled",
      true,
    );

    fireEvent.click(screen.getByRole("button", { name: e.expandAll }));
    fireEvent.click(screen.getByRole("switch", { name: "word:CreateBoard" }));
    fireEvent.click(screen.getByRole("button", { name: e.save }));

    const dialog = screen.getByRole("alertdialog");
    expect(within(dialog).getByText("word:CreateBoard")).toBeTruthy();
    expect(onSave).not.toHaveBeenCalled();
    fireEvent.click(
      within(dialog).getByRole("button", { name: "Lưu cho 3 người" }),
    );

    await waitFor(() => expect(onSave).toHaveBeenCalledTimes(1));
    expect(onSave.mock.calls[0]?.[1]).toBe(audit);
    expect(onSave.mock.calls[0]?.[0]).toMatchObject({
      added: ["ReadAudit"],
      removed: ["CreateBoard"],
    });
  });

  it("keeps the changes after a failed save and retries with the same key", async () => {
    const onSave = vi
      .fn()
      .mockRejectedValueOnce(new TypeError("network"))
      .mockResolvedValueOnce(undefined);
    const { e } = renderEditor({ ...fresh, role: audit }, { onSave });

    fireEvent.change(screen.getByLabelText(e.name), {
      target: { value: "Kiểm toán" },
    });
    fireEvent.click(screen.getByRole("button", { name: e.save }));

    const alert = await screen.findByRole("alert");
    expect(alert.textContent).toContain(e.failed.failed);
    expect(screen.getByLabelText(e.name)).toHaveProperty("value", "Kiểm toán");

    fireEvent.click(
      within(alert).getByRole("button", { name: e.failed.retry }),
    );
    await waitFor(() => expect(onSave).toHaveBeenCalledTimes(2));
    expect(onSave.mock.calls[1]?.[2]).toBe(onSave.mock.calls[0]?.[2]);
  });

  it("offers the latest version when someone else saved first", async () => {
    const onRetry = vi.fn();
    const onSave = vi.fn().mockRejectedValue({ status: 412 });
    const { e } = renderEditor({ ...fresh, role: audit }, { onSave, onRetry });

    fireEvent.change(screen.getByLabelText(e.name), {
      target: { value: "Kiểm toán" },
    });
    fireEvent.click(screen.getByRole("button", { name: e.save }));

    const alert = await screen.findByRole("alert");
    expect(alert.textContent).toContain(e.failed.stale);
    fireEvent.click(
      within(alert).getByRole("button", { name: e.failed.reload }),
    );
    expect(onRetry).toHaveBeenCalledTimes(1);
  });

  it("asks before leaving with unsaved changes", () => {
    const onNavigate = vi.fn();
    const { e } = renderEditor({ ...fresh, role: audit }, { onNavigate });

    fireEvent.change(screen.getByLabelText(e.name), {
      target: { value: "Kiểm toán" },
    });
    fireEvent.click(screen.getByRole("link", { name: e.back }));

    const dialog = screen.getByRole("alertdialog", { name: e.leave.title });
    expect(onNavigate).not.toHaveBeenCalled();
    fireEvent.click(
      within(dialog).getByRole("button", { name: e.leave.leave }),
    );
    expect(onNavigate).toHaveBeenCalledWith("/w/admin/roles");
  });

  it("fills the form when the role arrives after the page opened", () => {
    const { props, view, e } = renderEditor({ status: "loading" });

    view.rerender(
      <AccountRoleEditorSurface {...props} state={{ ...fresh, role: audit }} />,
    );

    expect(screen.getByLabelText(e.name)).toHaveProperty(
      "value",
      "Kiểm toán nội bộ",
    );
    expect(screen.getByRole("status").textContent).toBe(e.barClean);
  });

  it("says when the role is gone", () => {
    const onNavigate = vi.fn();
    const { e } = renderEditor({ status: "not-found" }, { onNavigate });
    const alert = screen.getByRole("alert");
    expect(alert.textContent).toContain(e.notFound);
    fireEvent.click(within(alert).getByRole("button", { name: e.back }));
    expect(onNavigate).toHaveBeenCalledWith("/w/admin/roles");
  });

  it("keeps the page busy while the role loads, offers a retry after a failed load and turns people without access away", () => {
    const loading = renderEditor({ status: "loading" });
    expect(screen.getByRole("status").textContent).toBe(
      loading.props.copy.roles.loading,
    );
    expect(screen.queryByLabelText(loading.e.name)).toBeNull();
    loading.view.unmount();

    const onRetry = vi.fn();
    const failed = renderEditor({ status: "error" }, { onRetry });
    fireEvent.click(
      within(screen.getByRole("alert")).getByRole("button", {
        name: failed.props.copy.roles.retry,
      }),
    );
    expect(onRetry).toHaveBeenCalledTimes(1);
    failed.view.unmount();

    const onHome = vi.fn();
    const forbidden = renderEditor({ status: "forbidden" }, { onHome });
    expect(screen.queryByLabelText(forbidden.e.name)).toBeNull();
    fireEvent.click(
      screen.getByRole("button", {
        name: forbidden.props.copy.forbidden.home,
      }),
    );
    expect(onHome).toHaveBeenCalledTimes(1);
  });

  it("shows the save as pending and sends nothing twice while it is in flight", async () => {
    let finish: () => void = () => undefined;
    const onSave = vi.fn(
      () =>
        new Promise<void>((resolve) => {
          finish = resolve;
        }),
    );
    const onNavigate = vi.fn();
    const { e } = renderEditor(fresh, { onSave, onNavigate });
    fireEvent.change(screen.getByLabelText(e.name), {
      target: { value: "Kiểm soát chi phí" },
    });
    fireEvent.click(screen.getByRole("radio", { name: /Thành viên/ }));
    fireEvent.click(screen.getByRole("switch", { name: "word:ReadAudit" }));
    fireEvent.click(screen.getByRole("button", { name: e.create }));

    const pending = await screen.findByRole("button", { name: e.saving });
    expect(pending).toHaveProperty("disabled", true);
    fireEvent.click(pending);
    expect(onSave).toHaveBeenCalledTimes(1);
    finish();
    await waitFor(() => expect(onNavigate).toHaveBeenCalled());
  });

  it("shows a frozen role read-only after a downgrade", () => {
    const { e } = renderEditor(
      { status: "ready", roles: [audit], catalog, role: audit },
      {
        overview: {
          ...overview,
          plan: { name: "Business", customRoles: false },
        },
      },
    );

    expect(
      screen.getByText(
        /Vai trò đang đóng băng vì tài khoản đã xuống gói Business/,
      ),
    ).toBeTruthy();
    expect(screen.getByLabelText(new RegExp(e.name)).matches(":disabled")).toBe(
      true,
    );
    expect(screen.getByText(e.barFrozen)).toBeTruthy();
    expect(
      (screen.getByRole("button", { name: e.save }) as HTMLButtonElement)
        .disabled,
    ).toBe(true);
    expect(screen.queryByRole("alert")).toBeNull();
  });
});

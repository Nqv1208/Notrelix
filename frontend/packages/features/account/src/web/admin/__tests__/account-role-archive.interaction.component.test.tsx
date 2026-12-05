import { describe, expect, it, vi } from "vitest";
import { fireEvent, renderPureUi, screen, waitFor } from "@notrelix/testing";

import {
  archiveTargetLock,
  grantedActions,
  moveDifference,
  parseCustomRoles,
  parsePermissionCatalog,
  roleArchiveFailureOf,
} from "../../../core/roles";
import { accountAdminCopy } from "../account-admin.copy";
import {
  RoleArchiveDialog,
  type RoleArchiveDialogProps,
} from "../account-role-archive-dialog";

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
      action: "InviteMember",
      area: "people",
      canAdd: true,
      canRemove: true,
      baseline: {
        owner: "allow",
        admin: "allow",
        member: "allow",
        guest: "deny",
      },
    },
  ],
});

const roles = parseCustomRoles({
  roles: [
    {
      id: "r-audit",
      name: "Kiểm toán nội bộ",
      baseRole: "Member",
      status: "Active",
      addedActions: ["ReadAudit"],
      removedActions: ["CreateBoard"],
      version: 4,
      memberCount: 3,
    },
    {
      id: "r-staff",
      name: "Điều phối nhân sự",
      baseRole: "Member",
      status: "Active",
      addedActions: [],
      removedActions: [],
      version: 1,
      memberCount: 2,
    },
    {
      id: "r-admin",
      name: "Quản trị dự án",
      baseRole: "Admin",
      status: "Active",
      addedActions: [],
      removedActions: [],
      version: 1,
      memberCount: 1,
    },
    {
      id: "r-guest",
      name: "Khách đối tác",
      baseRole: "Guest",
      status: "Active",
      addedActions: [],
      removedActions: [],
      version: 1,
      memberCount: 1,
    },
    {
      id: "r-lead",
      name: "Trưởng nhóm dự án",
      baseRole: "Member",
      status: "Active",
      addedActions: [],
      removedActions: [],
      version: 2,
      memberCount: 0,
    },
  ],
});
const byId = (id: string) => {
  const role = roles.find((r) => r.id === id);
  if (!role) throw new Error(id);
  return role;
};

function renderDialog(rest: Partial<RoleArchiveDialogProps> = {}) {
  const props: RoleArchiveDialogProps = {
    copy: accountAdminCopy("vi"),
    role: byId("r-audit"),
    roles,
    catalog,
    onClose: vi.fn(),
    onArchive: vi.fn().mockResolvedValue(undefined),
    onArchived: vi.fn(),
    ...rest,
  };
  renderPureUi(<RoleArchiveDialog {...props} />);
  return props;
}

describe("archive rules", () => {
  it("locks a higher base and another kind of person, and counts the move", () => {
    const audit = byId("r-audit");
    expect(archiveTargetLock(audit, byId("r-staff"))).toBeNull();
    expect(archiveTargetLock(audit, byId("r-admin"))).toBe("higher-base");
    expect(archiveTargetLock(audit, byId("r-guest"))).toBe("other-kind");

    const from = grantedActions(
      catalog,
      "Member",
      ["ReadAudit"],
      ["CreateBoard"],
    );
    expect(moveDifference(from, grantedActions(catalog, "Member"))).toEqual({
      gained: 1,
      lost: 1,
    });
  });

  it("reads a changed holder list as stale", () => {
    expect(roleArchiveFailureOf({ status: 412 })).toBe("stale");
    expect(
      roleArchiveFailureOf({
        status: 422,
        ruleCode: "Governance_Role_ArchiveNeedsTarget",
      }),
    ).toBe("stale");
    expect(roleArchiveFailureOf({ status: 403 })).toBe("forbidden");
    expect(roleArchiveFailureOf(new Error("network"))).toBe("failed");
  });
});

describe("RoleArchiveDialog", () => {
  it("sends the holders back to the base role by default", async () => {
    const props = renderDialog();

    expect(
      (screen.getByRole("radio", { name: /^Thành viên/ }) as HTMLInputElement)
        .checked,
    ).toBe(true);
    expect(
      (
        screen.getByRole("radio", {
          name: /Quản trị dự án/,
        }) as HTMLInputElement
      ).disabled,
    ).toBe(true);
    expect(
      (screen.getByRole("radio", { name: /Khách đối tác/ }) as HTMLInputElement)
        .disabled,
    ).toBe(true);
    expect(screen.getByText(/được thêm 1 hành động, mất 1/)).toBeTruthy();

    fireEvent.click(
      screen.getByRole("button", { name: "Lưu trữ và chuyển 3 người" }),
    );

    await waitFor(() =>
      expect(props.onArchived).toHaveBeenCalledWith(
        byId("r-audit"),
        "Thành viên",
      ),
    );
    expect(props.onArchive).toHaveBeenCalledWith(
      byId("r-audit"),
      { kind: "base" },
      expect.any(String),
    );
  });

  it("moves the holders to a chosen role of the same base", async () => {
    const props = renderDialog();

    fireEvent.click(screen.getByRole("radio", { name: /Điều phối nhân sự/ }));
    fireEvent.click(
      screen.getByRole("button", { name: "Lưu trữ và chuyển 3 người" }),
    );

    await waitFor(() =>
      expect(props.onArchived).toHaveBeenCalledWith(
        byId("r-audit"),
        "Điều phối nhân sự",
      ),
    );
    expect(props.onArchive).toHaveBeenCalledWith(
      byId("r-audit"),
      { kind: "role", roleId: "r-staff" },
      expect.any(String),
    );
  });

  it("archives a role nobody holds without a choice", async () => {
    const props = renderDialog({ role: byId("r-lead") });

    expect(screen.queryByRole("radiogroup")).toBeNull();
    fireEvent.click(screen.getByRole("button", { name: "Lưu trữ" }));

    await waitFor(() =>
      expect(props.onArchived).toHaveBeenCalledWith(byId("r-lead"), null),
    );
    expect(props.onArchive).toHaveBeenCalledWith(
      byId("r-lead"),
      null,
      expect.any(String),
    );
  });

  it("keeps the choice after a network failure and retries with the same key", async () => {
    const onArchive = vi
      .fn()
      .mockRejectedValueOnce(new Error("network"))
      .mockResolvedValueOnce(undefined);
    const props = renderDialog({ onArchive });

    fireEvent.click(screen.getByRole("radio", { name: /Điều phối nhân sự/ }));
    fireEvent.click(
      screen.getByRole("button", { name: "Lưu trữ và chuyển 3 người" }),
    );

    expect((await screen.findByRole("alert")).textContent).toContain(
      "Không lưu trữ được.",
    );
    expect(
      (
        screen.getByRole("radio", {
          name: /Điều phối nhân sự/,
        }) as HTMLInputElement
      ).checked,
    ).toBe(true);

    fireEvent.click(screen.getByRole("button", { name: "Thử lại" }));

    await waitFor(() => expect(props.onArchived).toHaveBeenCalled());
    expect(onArchive.mock.calls[1]?.[2]).toBe(onArchive.mock.calls[0]?.[2]);
  });

  it("asks for a new choice when the holders changed", async () => {
    const onArchive = vi
      .fn()
      .mockRejectedValueOnce({ status: 412 })
      .mockResolvedValueOnce(undefined);
    renderDialog({ onArchive });

    fireEvent.click(
      screen.getByRole("button", { name: "Lưu trữ và chuyển 3 người" }),
    );

    expect((await screen.findByRole("alert")).textContent).toContain(
      "Danh sách người dùng vừa đổi",
    );
    fireEvent.click(
      screen.getByRole("button", { name: "Lưu trữ và chuyển 3 người" }),
    );
    await waitFor(() => expect(onArchive).toHaveBeenCalledTimes(2));
    expect(onArchive.mock.calls[1]?.[2]).not.toBe(onArchive.mock.calls[0]?.[2]);
  });
});

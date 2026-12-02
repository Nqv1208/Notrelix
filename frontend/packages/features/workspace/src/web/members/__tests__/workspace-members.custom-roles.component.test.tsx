import { beforeAll, describe, expect, it, vi } from "vitest";
import {
  fireEvent,
  renderPureUi,
  screen,
  waitFor,
  within,
} from "@notrelix/testing";

import {
  membersCopyFixture,
  membersDefaultScenario,
} from "../../../verification/workspace-members-fixtures";
import type {
  CustomRoleChoice,
  MemberCustomRoles,
} from "../member-custom-role";
import { WorkspaceMembersSurface } from "../workspace-members-surface";

beforeAll(() => {
  Element.prototype.scrollIntoView = () => undefined;
  Element.prototype.hasPointerCapture = () => false;
  Element.prototype.releasePointerCapture = () => undefined;
});

const copy = membersCopyFixture();

const audit: CustomRoleChoice = {
  id: "r-audit",
  name: "Internal audit",
  base: "member",
  here: 1,
  diff: "+2 −8",
};

function customRoles(
  overrides: Partial<MemberCustomRoles> = {},
): MemberCustomRoles {
  return {
    choices: [audit],
    frozen: false,
    held: new Map(),
    manageHref: null,
    describe: () => ({
      gained: ["Read audit log", "See billing"],
      lost: ["Create boards"],
    }),
    onChange: vi.fn(async () => null),
    ...overrides,
  };
}

function renderWith(roles: MemberCustomRoles) {
  const scenario = membersDefaultScenario();
  return renderPureUi(
    <WorkspaceMembersSurface
      {...scenario}
      onTabChange={vi.fn()}
      onChangeRole={vi.fn()}
      onRemove={vi.fn()}
      onSuspend={vi.fn()}
      onActivate={vi.fn()}
      onInvite={vi.fn()}
      onRevoke={vi.fn()}
      onRetryMembers={vi.fn()}
      onRetryInvitations={vi.fn()}
      customRoles={roles}
    />,
  );
}

function rowOf(name: string): HTMLElement {
  return screen.getByText(name).closest("tr") as HTMLElement;
}

describe("custom roles on the Members page", () => {
  it("offers custom roles in their own group and confirms the change with what the person gains and loses", async () => {
    const roles = customRoles();
    renderWith(roles);
    fireEvent.keyDown(within(rowOf("Grace Hopper")).getByRole("combobox"), {
      key: "Enter",
    });
    expect(screen.getByText(copy.customRoles.group)).toBeTruthy();
    fireEvent.click(screen.getByRole("option", { name: /Internal audit/ }));

    const dialog = screen.getByRole("alertdialog", {
      name: "Change Grace Hopper's role?",
    });
    expect(dialog.textContent).toContain("Gains 2:");
    expect(dialog.textContent).toContain("Read audit log, See billing");
    expect(dialog.textContent).toContain("Loses 1:");
    expect(roles.onChange).not.toHaveBeenCalled();

    fireEvent.click(
      within(dialog).getByRole("button", {
        name: copy.customRoles.changeAction,
      }),
    );
    await waitFor(() => expect(screen.queryByRole("alertdialog")).toBeNull());
    expect(roles.onChange).toHaveBeenCalledWith(
      expect.objectContaining({ userId: "u-grace" }),
      { kind: "custom", role: audit },
    );
  });

  it("shows the held role on the row and takes it off from the row menu", async () => {
    const roles = customRoles({ held: new Map([["u-grace", audit]]) });
    renderWith(roles);
    const row = rowOf("Grace Hopper");
    expect(within(row).getByRole("combobox").textContent).toContain(
      "Internal audit",
    );
    expect(row.textContent).toContain("based on Member");

    fireEvent.keyDown(
      within(row).getByRole("button", { name: "Actions for Grace Hopper" }),
      { key: "Enter" },
    );
    fireEvent.click(
      screen.getByRole("menuitem", { name: copy.customRoles.removeAction }),
    );
    const dialog = screen.getByRole("alertdialog", {
      name: "Remove Grace Hopper's custom role?",
    });
    expect(dialog.textContent).toContain("Grace Hopper returns to Member");
    fireEvent.click(
      within(dialog).getByRole("button", {
        name: copy.customRoles.removeAction,
      }),
    );
    await waitFor(() =>
      expect(roles.onChange).toHaveBeenCalledWith(
        expect.objectContaining({ userId: "u-grace" }),
        { kind: "builtin", role: "member" },
      ),
    );
  });

  it("keeps the dialog open with the reason when the server refuses", async () => {
    const roles = customRoles({
      onChange: vi.fn(async () => "no-seat" as const),
    });
    renderWith(roles);
    fireEvent.keyDown(within(rowOf("Grace Hopper")).getByRole("combobox"), {
      key: "Enter",
    });
    fireEvent.click(screen.getByRole("option", { name: /Internal audit/ }));
    const dialog = screen.getByRole("alertdialog");
    fireEvent.click(
      within(dialog).getByRole("button", {
        name: copy.customRoles.changeAction,
      }),
    );
    expect((await within(dialog).findByRole("alert")).textContent).toBe(
      copy.customRoles.failed["no-seat"],
    );
  });

  it("lists frozen custom roles but does not let them be chosen", () => {
    renderWith(customRoles({ frozen: true }));
    fireEvent.keyDown(within(rowOf("Grace Hopper")).getByRole("combobox"), {
      key: "Enter",
    });
    expect(screen.getByText(copy.customRoles.groupFrozen)).toBeTruthy();
    const option = screen.getByRole("option", { name: /Internal audit/ });
    expect(option.getAttribute("aria-disabled")).toBe("true");
  });
});

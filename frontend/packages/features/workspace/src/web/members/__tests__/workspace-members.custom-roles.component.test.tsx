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
import type { WorkspaceMember } from "../../../core/types/workspace";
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
    seats: null,
    billingManagers: ["Ada Lovelace"],
    recheckSeats: vi.fn(),
    billingHref: "/billing",
    describe: () => ({
      gained: ["Read audit log", "See billing"],
      lost: ["Create boards"],
    }),
    onChange: vi.fn(async () => null),
    assignMany: vi.fn(
      async (members: readonly WorkspaceMember[]) =>
        new Map(members.map((m) => [m.userId, null] as const)),
    ),
    ...overrides,
  };
}

function renderWith(roles: MemberCustomRoles, activeGuest = false) {
  const base = membersDefaultScenario();
  // The fixture's guest is suspended; the seat scenes need one who can be given a role.
  const scenario =
    activeGuest && base.members.status === "ready"
      ? {
          ...base,
          members: {
            ...base.members,
            data: base.members.data.map((m) =>
              m.userId === "u-sam"
                ? { ...m, membership: "active" as const }
                : m,
            ),
          },
        }
      : base;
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
  it("FUI[workspace.members:custom-role] offers custom roles in their own group and confirms the change with what the person gains and loses", async () => {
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

  describe("giving one role to several people", () => {
    function openBulk() {
      fireEvent.click(
        screen.getByRole("button", { name: copy.customRoles.bulk.open }),
      );
      return screen.getByRole("dialog");
    }

    it("dims the Owner and anyone who already holds the role, with the reason", () => {
      renderWith(customRoles({ held: new Map([["u-grace", audit]]) }));
      const dialog = openBulk();
      const ada = within(dialog).getByRole("checkbox", {
        name: "Ada Lovelace",
      });
      expect(ada.matches(":disabled")).toBe(true);
      expect(dialog.textContent).toContain(copy.customRoles.bulk.ownerKeeps);
      expect(
        within(dialog)
          .getByRole("checkbox", { name: "Grace Hopper" })
          .matches(":disabled"),
      ).toBe(true);
      expect(dialog.textContent).toContain(copy.customRoles.bulk.alreadyHeld);
      expect(
        within(dialog)
          .getByRole("button", { name: copy.customRoles.bulk.review })
          .matches(":disabled"),
      ).toBe(true);
    });

    it("FUI[workspace.members:custom-role-bulk] warns about a demoted Admin, holds a Guest until the seat is confirmed, then reports each person", async () => {
      const assignMany = vi.fn(
        async () =>
          new Map<string, "gone" | null>([
            ["u-alan", null],
            ["u-sam", "gone"],
          ]),
      );
      renderWith(customRoles({ assignMany }));
      let dialog = openBulk();
      fireEvent.click(
        within(dialog).getByRole("checkbox", { name: "Alan Turing" }),
      );
      fireEvent.click(
        within(dialog).getByRole("checkbox", { name: "Sam Okafor" }),
      );
      fireEvent.click(
        within(dialog).getByRole("button", {
          name: copy.customRoles.bulk.review,
        }),
      );

      dialog = screen.getByRole("dialog");
      expect(
        within(dialog).getByRole("listitem", { name: "Alan Turing" })
          .textContent,
      ).toContain(copy.customRoles.bulk.demoted);
      const sam = within(dialog).getByRole("listitem", { name: "Sam Okafor" });
      expect(sam.textContent).toContain(copy.customRoles.bulk.guestSeat);
      const give = within(dialog).getByRole("button", {
        name: "Give to 2 people",
      });
      expect(give.matches(":disabled")).toBe(true);
      expect(dialog.textContent).toContain(
        "Tick the confirmation for Sam Okafor to give the role.",
      );

      fireEvent.click(within(sam).getByRole("checkbox"));
      expect(give.matches(":disabled")).toBe(false);
      fireEvent.click(give);

      const results = await screen.findByRole("dialog", {
        name: "Results of giving “Internal audit”",
      });
      expect(assignMany).toHaveBeenCalledTimes(1);
      expect(results.textContent).toContain("1 given · 1 not given");
      expect(
        within(results).getByRole("listitem", { name: "Alan Turing" })
          .textContent,
      ).toContain("Given. Down from Admin to Member.");
      expect(
        within(results).getByRole("listitem", { name: "Sam Okafor" })
          .textContent,
      ).toContain(
        "Not given: this person is no longer in the workspace. Nothing changed for them.",
      );
    });

    it("is not offered while custom roles are frozen", () => {
      renderWith(customRoles({ frozen: true }));
      expect(
        screen.queryByRole("button", { name: copy.customRoles.bulk.open }),
      ).toBeNull();
    });
  });

  describe("a Guest given a role based on Member", () => {
    const partner: CustomRoleChoice = {
      id: "r-partner",
      name: "Partner guest",
      base: "guest",
      here: 0,
      diff: "−3",
    };

    function chooseFor(name: string, role: RegExp) {
      fireEvent.keyDown(within(rowOf(name)).getByRole("combobox"), {
        key: "Enter",
      });
      fireEvent.click(screen.getByRole("option", { name: role }));
      return screen.getByRole("alertdialog");
    }

    it("shows the seat count and gives only after the seat is confirmed", () => {
      renderWith(customRoles({ seats: { used: 4, limit: 10 } }), true);
      const dialog = chooseFor("Sam Okafor", /Internal audit/);
      expect(dialog.textContent).toContain(
        "Seats checked: 6 free, 5 after this.",
      );
      const give = within(dialog).getByRole("button", {
        name: copy.customRoles.seat.giveAndSeat,
      });
      expect(give.matches(":disabled")).toBe(true);
      fireEvent.click(within(dialog).getByRole("checkbox"));
      expect(give.matches(":disabled")).toBe(false);
    });

    it("refuses at once when no seat is left and names the ways out", () => {
      renderWith(customRoles({ seats: { used: 10, limit: 10 } }), true);
      const dialog = chooseFor("Sam Okafor", /Internal audit/);
      expect(
        screen.getByRole("alertdialog", {
          name: copy.customRoles.seat.fullTitle,
        }),
      ).toBeTruthy();
      expect(dialog.textContent).toContain("No seats left: 10 of 10");
      expect(dialog.textContent).toContain("Ada Lovelace");
      expect(within(dialog).getByRole("checkbox").matches(":disabled")).toBe(
        true,
      );
      expect(
        within(dialog)
          .getByRole("button", { name: copy.customRoles.seat.give })
          .matches(":disabled"),
      ).toBe(true);
      expect(
        within(dialog).getByRole("link", {
          name: copy.customRoles.seat.viewPlan,
        }),
      ).toBeTruthy();
    });

    it("unticks and reads the seats again when the last seat went while confirming", async () => {
      const recheckSeats = vi.fn();
      renderWith(
        customRoles({
          seats: { used: 9, limit: 10 },
          recheckSeats,
          onChange: vi.fn(async () => "no-seat" as const),
        }),
        true,
      );
      const dialog = chooseFor("Sam Okafor", /Internal audit/);
      const tick = within(dialog).getByRole("checkbox");
      fireEvent.click(tick);
      fireEvent.click(
        within(dialog).getByRole("button", {
          name: copy.customRoles.seat.giveAndSeat,
        }),
      );
      const alert = await within(dialog).findByRole("alert");
      expect(alert.textContent).toContain(
        "Nothing changed; Sam Okafor is still a Guest.",
      );
      expect(recheckSeats).toHaveBeenCalled();
      expect(tick.getAttribute("aria-checked")).toBe("false");
    });

    it("asks nothing more when the role keeps them a guest", () => {
      renderWith(
        customRoles({
          choices: [audit, partner],
          seats: { used: 10, limit: 10 },
        }),
        true,
      );
      const dialog = chooseFor("Sam Okafor", /Partner guest/);
      expect(dialog.textContent).toContain(copy.customRoles.seat.staysGuest);
      expect(within(dialog).queryByRole("checkbox")).toBeNull();
      expect(
        within(dialog)
          .getByRole("button", { name: copy.customRoles.changeAction })
          .matches(":disabled"),
      ).toBe(false);
    });
  });

  describe("a member's roles and profile", () => {
    function openProfile(name: string) {
      fireEvent.keyDown(
        within(rowOf(name)).getByRole("button", {
          name: `Actions for ${name}`,
        }),
        { key: "Enter" },
      );
      fireEvent.click(
        screen.getByRole("menuitem", { name: copy.customRoles.profile.open }),
      );
      return screen.getByRole("dialog", { name });
    }

    it("FUI[workspace.members:role-profile] shows the built-in and the custom role as two labelled blocks", () => {
      renderWith(customRoles({ held: new Map([["u-grace", audit]]) }));
      const sheet = openProfile("Grace Hopper");
      const p = copy.customRoles.profile;
      expect(sheet.textContent).toContain(p.builtInEyebrow);
      expect(sheet.textContent).toContain(p.builtInTag);
      expect(sheet.textContent).toContain(p.customEyebrow);
      expect(sheet.textContent).toContain(p.customTag);
      expect(sheet.textContent).toContain("Internal audit");
      expect(sheet.textContent).toContain("+2");
      expect(sheet.textContent).toContain("−8");
      expect(
        within(sheet).getByRole("button", {
          name: copy.customRoles.removeAction,
        }),
      ).toBeTruthy();
    });

    it("says plainly when there is no custom role and takes no take-off action", () => {
      renderWith(customRoles());
      const sheet = openProfile("Grace Hopper");
      expect(sheet.textContent).toContain(copy.customRoles.profile.none);
      expect(sheet.textContent).toContain(copy.customRoles.profile.noneBody);
      expect(
        within(sheet).queryByRole("button", {
          name: copy.customRoles.removeAction,
        }),
      ).toBeNull();
    });

    it("takes the custom role off through the same confirmation", async () => {
      const roles = customRoles({ held: new Map([["u-grace", audit]]) });
      renderWith(roles);
      const sheet = openProfile("Grace Hopper");
      fireEvent.click(
        within(sheet).getByRole("button", {
          name: copy.customRoles.removeAction,
        }),
      );
      const dialog = screen.getByRole("alertdialog", {
        name: "Remove Grace Hopper's custom role?",
      });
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
  });
});

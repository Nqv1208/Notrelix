import { beforeAll, describe, expect, it, vi } from "vitest";
import { fireEvent, renderPureUi, screen } from "@notrelix/testing";

import {
  membersCopyFixture,
  membersInvitationsScenario,
} from "../../../verification/workspace-members-fixtures";
import type { InviteSeats } from "../invite-seats";
import { WorkspaceMembersSurface } from "../workspace-members-surface";

beforeAll(() => {
  Element.prototype.scrollIntoView = () => undefined;
  Element.prototype.hasPointerCapture = () => false;
  Element.prototype.releasePointerCapture = () => undefined;
});

const copy = membersCopyFixture();
const words = copy.invitations.seats;
const fill = (text: string, values: Record<string, number>) =>
  Object.entries(values).reduce(
    (filled, [name, value]) => filled.replaceAll(`{{${name}}}`, String(value)),
    text,
  );

function openInvite(seats: Partial<InviteSeats> | null) {
  const onNavigate = vi.fn();
  const onInvite = vi.fn();
  renderPureUi(
    <WorkspaceMembersSurface
      {...membersInvitationsScenario()}
      onTabChange={vi.fn()}
      onChangeRole={vi.fn()}
      onRemove={vi.fn()}
      onSuspend={vi.fn()}
      onActivate={vi.fn()}
      onInvite={onInvite}
      onInviteMany={vi.fn()}
      onRevoke={vi.fn()}
      onRetryMembers={vi.fn()}
      onRetryInvitations={vi.fn()}
      inviteSeats={
        seats && {
          member: { used: 7, limit: 10 },
          guest: { used: 5, limit: 5 },
          onHold: false,
          billing: { href: "/workspaces/w/billing", onNavigate },
          ...seats,
        }
      }
    />,
  );
  fireEvent.click(
    screen.getByRole("button", { name: copy.invitations.invitePeople }),
  );
  return { onNavigate, onInvite };
}

const type = (value: string) =>
  fireEvent.change(screen.getByLabelText(copy.invitations.emailLabel), {
    target: { value },
  });
const plans = () => screen.queryByRole("link", { name: words.openPlans });

describe("Free seats in the invitation dialog (Owner)", () => {
  it("FUI[workspace.members:invite-seats-free] says how many member seats are free and nothing more", () => {
    openInvite({});
    expect(
      screen.getByText(fill(words.free.member, { left: 3, limit: 10 })),
    ).toBeTruthy();
    expect(plans()).toBeNull();
  });

  it("FUI[workspace.members:invite-seats-guest] follows the role: guests have their own seats, and none is free", () => {
    const { onNavigate } = openInvite({});
    fireEvent.keyDown(
      screen.getByRole("combobox", { name: copy.invitations.roleLabel }),
      { key: "Enter" },
    );
    fireEvent.click(screen.getByRole("option", { name: copy.roles.guest }));
    expect(
      screen.getByText(fill(words.none.guest, { limit: 5 }), { exact: false }),
    ).toBeTruthy();
    expect(plans()?.getAttribute("href")).toBe("/workspaces/w/billing");
    fireEvent.click(plans()!);
    expect(onNavigate).toHaveBeenCalledTimes(1);
  });

  it("FUI[workspace.members:invite-seats-short] tells when more people are typed than seats are free", () => {
    openInvite({ member: { used: 8, limit: 10 } });
    type("a@minhan.vn, b@minhan.vn");
    expect(plans()).toBeNull();
    type("a@minhan.vn, b@minhan.vn, c@minhan.vn");
    expect(
      screen.getByText(fill(words.short.member, { left: 2, limit: 10 }), {
        exact: false,
      }),
    ).toBeTruthy();
    expect(plans()).not.toBeNull();
  });

  it("FUI[workspace.members:invite-seats-none] still sends the invitation when no seat is free: only joining needs one", () => {
    const { onInvite } = openInvite({ member: { used: 10, limit: 10 } });
    expect(
      screen.getByText(fill(words.none.member, { limit: 10 }), {
        exact: false,
      }),
    ).toBeTruthy();
    type("an@minhan.vn");
    fireEvent.click(
      screen.getByRole("button", { name: copy.invitations.send }),
    );
    expect(onInvite).toHaveBeenCalledWith({
      email: "an@minhan.vn",
      role: "member",
    });
  });

  it("FUI[workspace.members:invite-seats-hold] names the overdue payment instead of the free seats", () => {
    openInvite({ onHold: true });
    expect(screen.getByText(words.onHold, { exact: false })).toBeTruthy();
    expect(screen.getByRole("link", { name: words.openBilling })).toBeTruthy();
    expect(
      screen.queryByText(fill(words.free.member, { left: 3, limit: 10 })),
    ).toBeNull();
  });

  it("FUI[workspace.members:invite-seats-unlimited] says nothing on a plan without a seat limit, or to someone who may not read billing", () => {
    openInvite({ member: { used: 40, limit: null } });
    expect(plans()).toBeNull();
    expect(screen.queryByText(/member seats?/)).toBeNull();
  });

  it("FUI[workspace.members:invite-seats-absent] leaves the dialog as it is for an Admin", () => {
    openInvite(null);
    expect(screen.queryByText(/member seats?/)).toBeNull();
    expect(screen.getByLabelText(copy.invitations.emailLabel)).toBeTruthy();
  });
});

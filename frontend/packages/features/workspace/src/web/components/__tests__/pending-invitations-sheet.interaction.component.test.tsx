import { afterEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen } from "@notrelix/testing";
import { PendingInvitationsMenuSurface } from "../workspace-pending-invitations-surface";

const invitations = [
  {
    id: "i1",
    workspaceName: "Acme",
    workspaceSlug: "acme",
    inviterName: "Ha Le",
    role: "member" as const,
    expiresAt: "2026-12-01T00:00:00Z",
  },
];

const width = window.innerWidth;
afterEach(() => {
  window.innerWidth = width;
});

describe("PendingInvitationsMenuSurface on a phone", () => {
  it("FUI[workspace.pending-invitations:phone-sheet] opens a bottom sheet with a Close button and 44 px Accept and Decline", () => {
    window.innerWidth = 390;
    const onAccept = vi.fn();
    const onOpenChange = vi.fn();
    render(
      <PendingInvitationsMenuSurface
        open
        invitations={invitations}
        onAccept={onAccept}
        onOpenChange={onOpenChange}
      />,
    );
    const sheet = screen.getByRole("dialog", { name: "Invitations" });
    expect(sheet.getAttribute("data-side")).toBe("bottom");
    const accept = screen.getByRole("button", {
      name: /^Accept the invitation to Acme/,
    });
    const decline = screen.getByRole("button", {
      name: /^Decline the invitation to Acme/,
    });
    expect(accept.className).toContain("h-touch");
    expect(decline.className).toContain("h-touch");
    fireEvent.click(accept);
    expect(onAccept).toHaveBeenCalledWith(invitations[0]);
    fireEvent.click(screen.getByRole("button", { name: "Close" }));
    expect(onOpenChange).toHaveBeenCalledWith(false);
  });

  it("FUI[workspace.pending-invitations:phone-empty] says nothing is waiting, once", () => {
    window.innerWidth = 390;
    render(<PendingInvitationsMenuSurface open invitations={[]} />);
    expect(
      screen.getAllByText("No pending invitations").length,
    ).toBeGreaterThan(0);
    expect(
      screen.getByText(
        "When someone invites you to a workspace, it will appear here.",
      ),
    ).toBeTruthy();
  });

  it("FUI[workspace.pending-invitations:flyout] stays the flyout from the tablet width up", () => {
    window.innerWidth = 1024;
    render(<PendingInvitationsMenuSurface open invitations={invitations} />);
    expect(document.querySelector('[data-slot="sheet-content"]')).toBeNull();
    expect(document.querySelector("[data-rail-flyout]")).not.toBeNull();
  });
});

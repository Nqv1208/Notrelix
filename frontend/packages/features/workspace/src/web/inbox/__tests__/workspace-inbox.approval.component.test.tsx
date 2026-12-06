import { describe, expect, it, vi } from "vitest";
import { fireEvent, renderPureUi, screen } from "@notrelix/testing";

import {
  inboxCopyFixture,
  inboxDefaultScenario,
} from "../../../verification/workspace-inbox-fixtures";
import type { InboxActions } from "../inbox-models";
import { WorkspaceInboxSurface } from "../workspace-inbox-surface";

const copy = inboxCopyFixture("vi");

const actionsFixture = (pending: string[] = []): InboxActions => ({
  pendingIds: new Set(pending),
  onApprove: vi.fn(),
  onRequestChanges: vi.fn(),
  onReply: vi.fn(),
  onHandled: vi.fn(),
  onSnooze: vi.fn(),
  onMute: vi.fn(),
});

function renderInbox(actions?: InboxActions) {
  renderPureUi(
    <WorkspaceInboxSurface
      {...inboxDefaultScenario()}
      onMarkRead={vi.fn()}
      onMarkAllRead={vi.fn()}
      onOpenSettings={vi.fn()}
      onRetry={vi.fn()}
      actions={actions}
    />,
  );
}

// UC-COL-D06: a pending approval request shows Approve and Request changes to its named approver.
describe("approval notification in the reading pane", () => {
  it("offers Approve and Request changes while the request is pending, and calls the host with that notification", () => {
    const actions = actionsFixture();
    renderInbox(actions);
    fireEvent.click(screen.getByRole("button", { name: copy.read.approve }));
    expect(actions.onApprove).toHaveBeenCalledTimes(1);
    expect(vi.mocked(actions.onApprove).mock.calls[0]![0].id).toBe("n-sso");
    fireEvent.click(
      screen.getByRole("button", { name: copy.read.requestChanges }),
    );
    expect(actions.onRequestChanges).toHaveBeenCalledTimes(1);
    expect(screen.getByText(copy.read.approveNote)).toBeTruthy();
  });

  it("holds both buttons while the decision is being written, so it cannot be sent twice", () => {
    const actions = actionsFixture(["n-sso"]);
    renderInbox(actions);
    for (const name of [copy.read.approve, copy.read.requestChanges]) {
      const button = screen.getByRole("button", { name });
      expect(button.getAttribute("aria-disabled")).toBe("true");
      fireEvent.click(button);
    }
    expect(actions.onApprove).not.toHaveBeenCalled();
    expect(actions.onRequestChanges).not.toHaveBeenCalled();
  });

  it("draws the buttons inert, with the reason, when the host has no write", () => {
    renderInbox(undefined);
    const approve = screen.getByRole("button", { name: copy.read.approve });
    expect(approve.getAttribute("aria-disabled")).toBe("true");
    expect(approve.getAttribute("title")).toBe(copy.read.actionUnavailable);
  });
});

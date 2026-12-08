import { describe, expect, it, vi } from "vitest";
import { renderPureUi } from "@notrelix/testing";

import {
  inboxCopyFixture,
  inboxDefaultScenario,
} from "../../../verification/workspace-inbox-fixtures";
import { WorkspaceInboxSurface } from "../workspace-inbox-surface";

const copy = inboxCopyFixture("vi");

// jsdom has no layout, so these assert the phone-safe classes on the containers that
// used to force #workspace-main wider than the 390 px screen.
describe("inbox page at phone width", () => {
  it("lets the toolbar scroll sideways instead of pushing the shell wider", () => {
    renderPureUi(
      <WorkspaceInboxSurface
        {...inboxDefaultScenario()}
        copy={copy}
        onMarkRead={vi.fn()}
        onMarkAllRead={vi.fn()}
        onOpenSettings={vi.fn()}
        onRetry={vi.fn()}
      />,
    );
    const toolbar = document.querySelector('[data-f="lbar"]');
    expect(toolbar).not.toBeNull();
    expect(toolbar!.className).toContain("max-md:overflow-x-auto");
  });

  it("lets the page title shrink and wrap on a phone rather than hold its full width", () => {
    renderPureUi(
      <WorkspaceInboxSurface
        {...inboxDefaultScenario()}
        copy={copy}
        onMarkRead={vi.fn()}
        onMarkAllRead={vi.fn()}
        onOpenSettings={vi.fn()}
        onRetry={vi.fn()}
      />,
    );
    const title = document.querySelector('[data-f="h1"]');
    expect(title).not.toBeNull();
    expect(title!.className).toContain("max-md:min-w-0");
    expect(title!.className).toContain("max-md:break-words");
    expect(title!.className).not.toContain("max-md:shrink-0");
  });
});

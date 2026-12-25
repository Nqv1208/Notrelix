import { describe, expect, it, vi } from "vitest";
import { fireEvent, renderPureUi, screen, within } from "@notrelix/testing";
import { docsCopy } from "../../verification/docs-ui-fixtures";
import type { DocActivityPanel } from "../doc-page-models";
import { DocSidePanelSurface } from "../doc-page-surfaces";

const a = docsCopy.activity;

function activity(over: Partial<DocActivityPanel> = {}): DocActivityPanel {
  return {
    status: "ready",
    entries: [
      {
        id: "e2",
        actor: "Lan",
        phrase: a.restored,
        at: "2026-11-20T09:00:00Z",
        when: "20/11 09:00",
      },
      {
        id: "e1",
        actor: "Minh",
        phrase: a.renamed,
        at: "2026-11-19T09:00:00Z",
        when: "19/11 09:00",
      },
    ],
    onRetry: vi.fn(),
    ...over,
  };
}

function show(panel?: DocActivityPanel) {
  return renderPureUi(
    <DocSidePanelSurface
      copy={docsCopy}
      tab="activity"
      tasks={[]}
      relatedDocs={[]}
      toc={[]}
      comments={[]}
      activity={panel}
    />,
  );
}

// UC-DCT-J08 / UC-COL-D09: the page's activity feed in the side panel.
describe("the Activity tab of the side panel", () => {
  it("adds the tab only when the page hands it a feed", () => {
    show(activity());
    expect(
      screen.getByRole("tab", { name: docsCopy.panel.activity }),
    ).toBeTruthy();
  });

  it("has no Activity tab without a feed", () => {
    show(undefined);
    expect(
      screen.queryByRole("tab", { name: docsCopy.panel.activity }),
    ).toBeNull();
  });

  it("FUI[docs.page.side-panel:activity] lists who did what, newest first, with the time", () => {
    show(activity());
    const items = screen.getAllByRole("listitem");
    expect(items[0]!.textContent).toContain("Lan");
    expect(items[0]!.textContent).toContain(a.restored);
    expect(items[1]!.textContent).toContain(a.renamed);
    expect(items[0]!.querySelector("time")?.getAttribute("dateTime")).toBe(
      "2026-11-20T09:00:00Z",
    );
  });

  it("shows the loading and empty states", () => {
    const { unmount } = show(activity({ status: "loading", entries: [] }));
    expect(screen.getByRole("status").textContent).toBe(a.loading);
    unmount();
    show(activity({ entries: [] }));
    expect(screen.getByText(a.empty)).toBeTruthy();
  });

  it("shows the failure with a retry", () => {
    const onRetry = vi.fn();
    show(activity({ status: "error", entries: [], onRetry }));
    const alert = screen.getByRole("alert");
    expect(alert.textContent).toContain(a.error);
    fireEvent.click(within(alert).getByRole("button", { name: a.retry }));
    expect(onRetry).toHaveBeenCalledTimes(1);
  });
});

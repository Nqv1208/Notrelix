import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import {
  fireEvent,
  renderPureUi,
  screen,
  waitFor,
  within,
} from "@notrelix/testing";

import { HEADER, docsCopy } from "../../verification/docs-ui-fixtures";
import { DocPageBarSurface } from "../doc-page-surfaces";

const realMatchMedia = window.matchMedia;

beforeEach(() => {
  // A 320 px phone: the phone breakpoint (767 px, `max-md`) is reached.
  window.matchMedia = ((query: string) => ({
    matches: query.includes("767px"),
  })) as typeof window.matchMedia;
});

afterEach(() => {
  window.matchMedia = realMatchMedia;
});

function bar(callbacks = {}, canShare = true) {
  return renderPureUi(
    <DocPageBarSurface
      copy={docsCopy}
      header={HEADER}
      saveState="saved"
      canShare={canShare}
      panelOpen={false}
      commentCount={2}
      callbacks={{
        onLeavePage: () => undefined,
        onOpenComments: () => undefined,
        onOpenShare: () => undefined,
        onOpenVersions: () => undefined,
        onPanelOpenChange: () => undefined,
        onPanelTab: () => undefined,
        ...callbacks,
      }}
    />,
  );
}

describe("the phone document bar and its More sheet (UC-DCT-H07)", () => {
  it("shows Back, Comments with its count and More, and no Share or Approve in the bar", () => {
    bar();
    const header = screen.getByRole("banner");
    expect(
      within(header).getByRole("button", { name: docsCopy.header.back }),
    ).toBeTruthy();
    expect(
      within(header).getByRole("button", { name: /Bình luận, 2 chuỗi/ }),
    ).toBeTruthy();
    expect(
      within(header).getByRole("button", { name: docsCopy.header.more }),
    ).toBeTruthy();
    expect(within(header).queryByText(docsCopy.header.share)).toBeNull();
    expect(within(header).queryByText(docsCopy.header.approve)).toBeNull();
  });

  it("FUI[docs.page.bar:phone-more] opens the sheet with Share, Approve, Contents and History as rows; Approve is disabled with its reason", async () => {
    const onOpenShare = vi.fn();
    const onOpenVersions = vi.fn();
    const onPanelTab = vi.fn();
    const onPanelOpenChange = vi.fn();
    bar({ onOpenShare, onOpenVersions, onPanelTab, onPanelOpenChange });

    fireEvent.click(screen.getByRole("button", { name: docsCopy.header.more }));
    const sheet = screen.getByRole("dialog", {
      name: docsCopy.header.moreSheet,
    });
    const rows = within(sheet)
      .getAllByRole("button")
      .map((row) => row.textContent);
    expect(rows).toEqual([
      "", // Close
      docsCopy.header.share,
      `${docsCopy.header.approve}${docsCopy.header.approveUnavailable}`,
      docsCopy.header.contents,
      docsCopy.panel.activity,
      docsCopy.header.history,
    ]);
    const approve = within(sheet).getByRole("button", {
      name: new RegExp(docsCopy.header.approve),
    });
    expect(approve.getAttribute("aria-disabled")).toBe("true");
    expect(approve.getAttribute("aria-describedby")).toBeTruthy();

    fireEvent.click(
      within(sheet).getByRole("button", { name: docsCopy.header.contents }),
    );
    await waitFor(() => expect(onPanelTab).toHaveBeenCalledWith("toc"));
    expect(onPanelOpenChange).toHaveBeenCalledWith(true);
    expect(screen.queryByRole("dialog")).toBeNull();
    expect(onOpenShare).not.toHaveBeenCalled();
    expect(onOpenVersions).not.toHaveBeenCalled();

    fireEvent.click(screen.getByRole("button", { name: docsCopy.header.more }));
    fireEvent.click(
      within(
        screen.getByRole("dialog", { name: docsCopy.header.moreSheet }),
      ).getByRole("button", { name: docsCopy.panel.activity }),
    );
    await waitFor(() => expect(onPanelTab).toHaveBeenCalledWith("activity"));
  });

  it("opens Share and History from their rows", async () => {
    const onOpenShare = vi.fn();
    const onOpenVersions = vi.fn();
    bar({ onOpenShare, onOpenVersions });
    const open = () =>
      fireEvent.click(
        screen.getByRole("button", { name: docsCopy.header.more }),
      );
    open();
    fireEvent.click(
      screen.getByRole("button", { name: docsCopy.header.share }),
    );
    await waitFor(() => expect(onOpenShare).toHaveBeenCalledTimes(1));
    open();
    fireEvent.click(
      screen.getByRole("button", { name: docsCopy.header.history }),
    );
    await waitFor(() => expect(onOpenVersions).toHaveBeenCalledTimes(1));
  });

  it("keeps Share disabled with its reason when the page cannot be shared", () => {
    const onOpenShare = vi.fn();
    bar({ onOpenShare }, false);
    fireEvent.click(screen.getByRole("button", { name: docsCopy.header.more }));
    const share = screen.getByRole("button", {
      name: new RegExp(docsCopy.header.share),
    });
    expect(share.getAttribute("aria-disabled")).toBe("true");
    expect(share.textContent).toContain(docsCopy.header.shareUnavailable);
    fireEvent.click(share);
    expect(onOpenShare).not.toHaveBeenCalled();
    expect(screen.getByRole("dialog")).toBeTruthy();
  });

  it("closes on Escape and returns focus to the More button", async () => {
    bar();
    const more = screen.getByRole("button", { name: docsCopy.header.more });
    more.focus();
    fireEvent.click(more);
    const sheet = screen.getByRole("dialog");
    fireEvent.keyDown(sheet, { key: "Escape" });
    expect(screen.queryByRole("dialog")).toBeNull();
    await waitFor(() => expect(document.activeElement).toBe(more));
  });

  it("Back leaves the page", () => {
    const onLeavePage = vi.fn();
    bar({ onLeavePage });
    fireEvent.click(screen.getByRole("button", { name: docsCopy.header.back }));
    expect(onLeavePage).toHaveBeenCalledTimes(1);
  });
});

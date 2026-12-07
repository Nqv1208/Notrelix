import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { renderPureUi, screen } from "@notrelix/testing";

import { docsCopy } from "../../verification/docs-ui-fixtures";
import { DocSidePanelSurface } from "../doc-page-surfaces";

const realMatchMedia = window.matchMedia;

function viewportAt(phone: boolean) {
  window.matchMedia = ((query: string) => ({
    matches: query.includes("767px") ? phone : false,
    addEventListener: () => undefined,
    removeEventListener: () => undefined,
  })) as unknown as typeof window.matchMedia;
}

afterEach(() => {
  window.matchMedia = realMatchMedia;
});

function comments(pendingQuote?: string) {
  return renderPureUi(
    <DocSidePanelSurface
      copy={docsCopy}
      tab="comments"
      tasks={[]}
      relatedDocs={[]}
      toc={[]}
      comments={[]}
      pendingQuote={pendingQuote}
      canComment
      callbacks={{ onPanelOpenChange: vi.fn(), onPanelTab: vi.fn() }}
    />,
  );
}

describe("the comments panel on a phone", () => {
  beforeEach(() => viewportAt(true));

  it("says there are no comments yet in the empty state", () => {
    comments();
    expect(screen.getByText(docsCopy.comments.emptyTitle)).toBeTruthy();
    expect(screen.getByText(docsCopy.comments.empty)).toBeTruthy();
  });

  it("names the page as the composer target, or the selection when one is quoted", () => {
    const { unmount } = comments();
    expect(
      screen.getByPlaceholderText(docsCopy.comments.composePlaceholder),
    ).toBeTruthy();
    unmount();

    comments("a quoted sentence");
    expect(
      screen.getByPlaceholderText(docsCopy.comments.composeOnSelection),
    ).toBeTruthy();
    expect(
      screen.queryByPlaceholderText(docsCopy.comments.composePlaceholder),
    ).toBeNull();
  });
});

describe("the comments panel on a desktop", () => {
  beforeEach(() => viewportAt(false));

  it("stays an inline aside with its tabs", () => {
    comments();
    expect(
      screen.getByRole("complementary", { name: docsCopy.panel.label }),
    ).toBeTruthy();
    expect(screen.getByRole("tablist")).toBeTruthy();
  });
});

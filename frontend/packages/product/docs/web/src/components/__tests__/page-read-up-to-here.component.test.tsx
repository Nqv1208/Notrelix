import { describe, expect, it } from "vitest";
import { renderPureUi, screen } from "@notrelix/testing";

import { COMMENTS, TOC, docsCopy } from "../../verification/docs-ui-fixtures";
import type { DocCommentView } from "../doc-page-models";
import { DocSidePanelSurface } from "../doc-page-surfaces";

const AUTHOR = COMMENTS[0]!.author;

const THREADS: readonly DocCommentView[] = [
  {
    id: "read",
    author: AUTHOR,
    quote: null,
    body: "Already read",
    when: "today",
    at: "2026-11-29T09:00:00Z",
  },
  {
    id: "fresh",
    author: AUTHOR,
    quote: null,
    body: "Something new",
    when: "today",
    at: "2026-11-29T11:00:00Z",
  },
];

function panel(
  tab: "comments" | "links",
  extra: { commentsReadBoundary?: string | null; commentsUnread?: boolean },
) {
  return renderPureUi(
    <DocSidePanelSurface
      copy={docsCopy}
      tab={tab}
      tasks={[]}
      relatedDocs={[]}
      toc={TOC}
      comments={THREADS}
      canComment
      {...extra}
    />,
  );
}

describe("page comments unread markers (UC-COL-G14)", () => {
  it("draws the read line between the read comment and the new one", () => {
    panel("comments", { commentsReadBoundary: "2026-11-29T10:00:00Z" });
    const line = screen.getByRole("separator", {
      name: "Đã đọc đến đây. 1 bình luận mới ở dưới",
    });
    const read = screen.getByText("Already read");
    const fresh = screen.getByText("Something new");
    expect(
      read.compareDocumentPosition(line) & Node.DOCUMENT_POSITION_FOLLOWING,
    ).toBeTruthy();
    expect(
      line.compareDocumentPosition(fresh) & Node.DOCUMENT_POSITION_FOLLOWING,
    ).toBeTruthy();
  });

  it("draws no line when the viewer never read the page's comments", () => {
    panel("comments", { commentsReadBoundary: null });
    expect(screen.queryByRole("separator")).toBeNull();
  });

  it("marks the Comments tab while new comments wait there", () => {
    panel("links", { commentsUnread: true });
    expect(
      screen.getByRole("tab", {
        name: `${docsCopy.panel.comments} 2, có bình luận mới`,
      }),
    ).toBeTruthy();
  });

  it("shows no mark on the Comments tab when nothing is new", () => {
    panel("links", { commentsUnread: false });
    expect(
      screen.getByRole("tab", { name: `${docsCopy.panel.comments} 2` }),
    ).toBeTruthy();
  });
});

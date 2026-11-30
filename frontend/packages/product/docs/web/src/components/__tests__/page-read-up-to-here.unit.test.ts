import { describe, expect, it } from "vitest";
import { COMMENTS } from "../../verification/docs-ui-fixtures";
import type { DocCommentView } from "../doc-page-models";
import { pageReadUpToHere } from "../doc-side-panel-surface";

const PERSON = COMMENTS[0]!.author;

function thread(
  id: string,
  at: string,
  options: { mine?: boolean; replies?: DocCommentView[] } = {},
): DocCommentView {
  return {
    id,
    author: PERSON,
    quote: null,
    body: id,
    when: "today",
    at,
    ...(options.mine ? { mine: true } : {}),
    ...(options.replies ? { replies: options.replies } : {}),
  };
}

const BOUNDARY = "2026-11-29T10:00:00Z";

describe("page comments read line (UC-COL-G14)", () => {
  it("goes above the first thread written after the boundary and counts the new ones", () => {
    const threads = [
      thread("old", "2026-11-29T09:00:00Z"),
      thread("new-1", "2026-11-29T11:00:00Z"),
      thread("new-2", "2026-11-29T12:00:00Z"),
    ];
    expect(pageReadUpToHere(threads, BOUNDARY)).toEqual({
      index: 1,
      unread: 2,
    });
  });

  it("goes above an older thread that got a new reply from someone else", () => {
    const threads = [
      thread("old", "2026-11-29T08:00:00Z", {
        replies: [thread("reply", "2026-11-29T11:00:00Z")],
      }),
      thread("new", "2026-11-29T12:00:00Z"),
    ];
    expect(pageReadUpToHere(threads, BOUNDARY)).toEqual({
      index: 0,
      unread: 2,
    });
  });

  it("ignores the viewer's own comments", () => {
    const threads = [
      thread("old", "2026-11-29T09:00:00Z"),
      thread("mine", "2026-11-29T11:00:00Z", { mine: true }),
    ];
    expect(pageReadUpToHere(threads, BOUNDARY)).toBeNull();
  });

  it("draws no line when nothing was read before", () => {
    const threads = [thread("new", "2026-11-29T11:00:00Z")];
    expect(pageReadUpToHere(threads, null)).toBeNull();
    expect(pageReadUpToHere(threads, undefined)).toBeNull();
  });
});

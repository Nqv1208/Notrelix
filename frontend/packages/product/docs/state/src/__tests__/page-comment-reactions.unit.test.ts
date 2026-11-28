import { describe, expect, it, vi } from "vitest";
import type { PageComment } from "@notrelix/docs-core";
import { createCommentApi } from "../api/comment.api";
import type { DocsApiClient } from "../api/page.api";
import { mapComment } from "../model/comment.mapper";
import { applyReaction } from "../query/hooks/use-react-to-comment";
import { testEndpoints } from "./test-endpoints";

const me = { userId: "u1", name: "An" };

function comment(reactions: PageComment["reactions"] = []): PageComment {
  return {
    id: "c1",
    pageId: "p1",
    blockId: null,
    authorId: "u2",
    body: "x",
    mentionIds: [],
    anchor: null,
    resolved: false,
    createdAt: "2026-11-28T09:00:00Z",
    updatedAt: "2026-11-28T09:00:00Z",
    reactions,
  };
}

describe("page comment reactions (UC-COL-A11)", () => {
  it("adds with PUT and withdraws with DELETE on the page's comment route", async () => {
    const api = {
      get: vi.fn(),
      post: vi.fn(),
      patch: vi.fn(),
      delete: vi.fn(),
      put: vi.fn(),
    };
    const comments = createCommentApi(
      api as typeof api & DocsApiClient,
      testEndpoints,
    );
    await comments.setReaction("p1", "c1", "👍", true);
    await comments.setReaction("p1", "c1", "👍", false);
    const path = `/pages/p1/comments/c1/reactions/${encodeURIComponent("👍")}`;
    expect(api.put).toHaveBeenCalledWith(path, undefined);
    expect(api.delete).toHaveBeenCalledWith(path);
  });

  it("reads the producer's reactions and drops an empty or nameless entry", () => {
    const mapped = mapComment(
      {
        id: "c1",
        userId: "u2",
        contentMd: "x",
        createdAt: "2026-11-28T09:00:00Z",
        isEdited: false,
        reactions: [
          {
            emoji: "🎉",
            count: 2,
            reactedByMe: true,
            users: [{ userId: "u1", name: "An" }, { name: "x" }],
          },
          { emoji: "👀", count: 0, reactedByMe: false, users: [] },
          { emoji: null, count: 1 },
        ],
      },
      "p1",
    );
    expect(mapped.reactions).toEqual([
      {
        emoji: "🎉",
        count: 2,
        reactedByMe: true,
        users: [{ userId: "u1", name: "An" }],
      },
    ]);
  });

  it("moves the viewer's emoji at once: a new chip, one more on a held one, none twice", () => {
    const added = applyReaction([comment()], {
      commentId: "c1",
      emoji: "🚀",
      on: true,
      viewer: me,
    });
    expect(added[0]?.reactions).toEqual([
      { emoji: "🚀", count: 1, reactedByMe: true, users: [me] },
    ]);
    const again = applyReaction(added, {
      commentId: "c1",
      emoji: "🚀",
      on: true,
      viewer: me,
    });
    expect(again[0]?.reactions?.[0]?.count).toBe(1);

    const other = applyReaction(
      [
        comment([
          {
            emoji: "🚀",
            count: 1,
            reactedByMe: false,
            users: [{ userId: "u3", name: "Bình" }],
          },
        ]),
      ],
      { commentId: "c1", emoji: "🚀", on: true, viewer: me },
    );
    expect(other[0]?.reactions?.[0]).toMatchObject({
      count: 2,
      reactedByMe: true,
    });
  });

  it("withdrawing the last one removes the chip; others keep theirs", () => {
    const removed = applyReaction(
      [comment([{ emoji: "👍", count: 1, reactedByMe: true, users: [me] }])],
      { commentId: "c1", emoji: "👍", on: false, viewer: me },
    );
    expect(removed[0]?.reactions).toEqual([]);

    const shared = applyReaction(
      [
        comment([
          {
            emoji: "👍",
            count: 2,
            reactedByMe: true,
            users: [me, { userId: "u3", name: "Bình" }],
          },
        ]),
      ],
      { commentId: "c1", emoji: "👍", on: false, viewer: me },
    );
    expect(shared[0]?.reactions?.[0]).toEqual({
      emoji: "👍",
      count: 1,
      reactedByMe: false,
      users: [{ userId: "u3", name: "Bình" }],
    });
  });
});

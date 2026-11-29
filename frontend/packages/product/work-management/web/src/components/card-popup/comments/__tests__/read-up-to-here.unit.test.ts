import { describe, expect, it } from "vitest";
import type { CardUpdate } from "@notrelix/work-management-core";
import { readUpToHere } from "../comments-column";

const ME = "user-me";

function comment(id: string, at: string, userId: string): CardUpdate {
  return {
    id,
    cardId: "card-1",
    author: {
      id: `m-${userId}`,
      userId,
      name: userId,
      initials: "XX",
      color: "#1E6FD0",
    },
    body: id,
    mentionUserIds: [],
    attachmentIds: [],
    createdAt: at,
  };
}

const entry = (update: CardUpdate | null, at: string, deleted = false) => ({
  at,
  update,
  deleted,
});

// Newest first, as the column shows it.
const feed = [
  entry(
    comment("c4", "2026-10-12T10:38:00Z", "user-kl"),
    "2026-10-12T10:38:00Z",
  ),
  entry(
    comment("c3", "2026-10-12T10:37:00Z", "user-mq"),
    "2026-10-12T10:37:00Z",
  ),
  entry(null, "2026-10-12T10:36:00Z"),
  entry(comment("c2", "2026-10-12T10:35:00Z", ME), "2026-10-12T10:35:00Z"),
  entry(
    comment("c1", "2026-10-11T16:20:00Z", "user-na"),
    "2026-10-11T16:20:00Z",
  ),
];

describe("readUpToHere (UC-COL-G14, Col-Unread-Kanban-Popup)", () => {
  it("puts the line above the first entry already read, counting new comments by others", () => {
    // Read up to 10:35: the 10:36 history entry is new too, so the line sits above c2.
    expect(readUpToHere(feed, "2026-10-12T10:35:00+00:00", ME)).toEqual({
      index: 3,
      unread: 2,
    });
  });

  it("draws no line when nothing was read before, or nothing is new", () => {
    expect(readUpToHere(feed, null, ME)).toBeNull();
    expect(readUpToHere(feed, undefined, ME)).toBeNull();
    expect(readUpToHere(feed, "2026-10-12T10:38:00Z", ME)).toBeNull();
  });

  it("never counts the viewer's own comments or a deleted placeholder as new", () => {
    const own = [
      entry(comment("c9", "2026-10-12T10:39:00Z", ME), "2026-10-12T10:39:00Z"),
      entry(
        comment("c8", "2026-10-12T10:38:30Z", "user-kl"),
        "2026-10-12T10:38:30Z",
        true,
      ),
      ...feed.slice(3),
    ];
    expect(readUpToHere(own, "2026-10-12T10:35:00Z", ME)).toBeNull();
  });
});

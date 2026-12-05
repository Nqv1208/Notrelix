import { describe, expect, it } from "vitest";
import { docPageCopy } from "../doc-page.copy";
import { editedAtLabel } from "../doc-page-mapping";
import {
  activityStatusOf,
  editedLineOf,
  toActivityEntries,
} from "../doc-activity-mapping";

const en = docPageCopy("en");

describe("page activity mapping (UC-DCT-J08)", () => {
  it("words each known fact in the reader's language and keeps the server phrase otherwise", () => {
    const entries = toActivityEntries(
      [
        {
          id: "1",
          actorId: "u1",
          actorName: "Lan",
          action: "renamed the page",
          type: "docs.page-renamed",
          createdAt: "2026-11-20T09:05:00Z",
          change: { from: "Plan", to: "Plan v2" },
        },
        {
          id: "2",
          actorId: "u2",
          actorName: null,
          action: "did something new",
          type: "docs.page-archived-forever",
          createdAt: "2026-11-19T09:00:00Z",
        },
        {
          id: "3",
          actorId: "u3",
          actorName: "Minh",
          action: "moved the page",
          type: "docs.page-moved",
          createdAt: "not a date",
        },
      ],
      en,
    );
    expect(entries[0]).toMatchObject({
      actor: "Lan",
      phrase: "renamed the page from “Plan” to “Plan v2”",
    });
    expect(entries[0]!.when).not.toBe("");
    expect(entries[1]).toMatchObject({
      actor: en.activity.someone,
      phrase: "did something new",
    });
    expect(entries[2]).toMatchObject({ phrase: en.activity.moved, when: "" });
  });

  it("words page creation and the page's comment facts (UC-COL-D09)", () => {
    const at = "2026-11-20T09:00:00Z";
    const [created, commented, resolved] = toActivityEntries(
      [
        {
          id: "1",
          actorId: "u",
          actorName: "Lan",
          action: "created the page",
          type: "docs.page-created",
          createdAt: at,
        },
        {
          id: "2",
          actorId: "u",
          actorName: "Lan",
          action: "commented on the page",
          type: "docs.page-commented",
          createdAt: at,
        },
        {
          id: "3",
          actorId: "u",
          actorName: "Lan",
          action: "resolved a comment",
          type: "docs.page-comment-resolved",
          createdAt: at,
        },
      ],
      docPageCopy("vi"),
    );
    const vi = docPageCopy("vi").activity;
    expect(created!.phrase).toBe(vi.created);
    expect(commented!.phrase).toBe(vi.commented);
    expect(resolved!.phrase).toBe(vi.commentResolved);
  });

  it("keeps the lines it has when a refetch fails", () => {
    expect(
      activityStatusOf({ isLoading: false, isError: true, hasData: true }),
    ).toBe("ready");
    expect(
      activityStatusOf({ isLoading: false, isError: true, hasData: false }),
    ).toBe("error");
    expect(
      activityStatusOf({ isLoading: true, isError: false, hasData: false }),
    ).toBe("loading");
  });
});

describe("the header's edited line (UC-DCT-J08)", () => {
  const now = new Date("2026-11-20T12:00:00Z");
  const entry = (id: string, actorName: string | null, createdAt: string) => ({
    id,
    actorId: `u-${id}`,
    actorName,
    action: "renamed the page",
    createdAt,
  });

  it("names the newest activity's actor and time, whatever the feed's order", () => {
    const line = editedLineOf(
      [
        entry("old", "Minh", "2026-11-19T09:00:00Z"),
        entry("new", "Lan", "2026-11-20T09:05:00Z"),
      ],
      "2026-11-01T00:00:00Z",
      en,
      now,
      () => "unused",
    );
    expect(line.by).toBe("Lan");
    expect(line.at).toBe(editedAtLabel(en, "2026-11-20T09:05:00Z", now));
  });

  it("asks the member list when the entry carries no name", () => {
    const line = editedLineOf(
      [entry("a", null, "2026-11-20T09:05:00Z")],
      "",
      en,
      now,
      (id) => `member ${id}`,
    );
    expect(line.by).toBe("member u-a");
  });

  it("falls back to the page's update time with no name when the feed is empty", () => {
    const line = editedLineOf([], "2026-11-18T08:00:00Z", en, now, () => "x");
    expect(line).toEqual({
      by: null,
      at: editedAtLabel(en, "2026-11-18T08:00:00Z", now),
    });
  });
});

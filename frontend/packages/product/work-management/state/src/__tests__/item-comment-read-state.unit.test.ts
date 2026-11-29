import { describe, expect, it } from "vitest";
import type { CardUpdate } from "@notrelix/work-management-core";
import { isAfter, newestComment } from "../queries/use-item-comment-read-state";

const update = (id: string, createdAt: string, deleted = false) =>
  ({ id, createdAt, deleted }) as CardUpdate;

describe("item comment read state (UC-COL-G14)", () => {
  it("reads up to the newest live comment or reply, whatever the list order", () => {
    expect(
      newestComment([
        update("a", "2026-10-12T10:00:00Z"),
        update("c", "2026-10-12T10:20:00Z"),
        update("b", "2026-10-12T10:10:00Z"),
        update("gone", "2026-10-12T10:30:00Z", true),
      ])?.id,
    ).toBe("c");
    expect(newestComment([])).toBeNull();
    expect(newestComment(undefined)).toBeNull();
  });

  it("compares instants, not spellings", () => {
    expect(isAfter("2026-10-12T10:00:01Z", "2026-10-12T10:00:00+00:00")).toBe(
      true,
    );
    expect(
      isAfter("2026-10-12T10:00:00.000Z", "2026-10-12T10:00:00+00:00"),
    ).toBe(false);
  });
});

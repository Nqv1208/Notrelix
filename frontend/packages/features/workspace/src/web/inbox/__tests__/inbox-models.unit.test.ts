import { describe, expect, it } from "vitest";
import {
  inboxNeedItems,
  inboxReadItems,
} from "../../../verification/workspace-inbox-fixtures";
import { inboxTabCounts, inTab } from "../inbox-models";

const items = [...inboxNeedItems(), ...inboxReadItems()];

describe("inboxTabCounts", () => {
  it("counts the rows a tab lists as it opens, so a tab never contradicts its list", () => {
    const counts = inboxTabCounts(items, "all", false);
    for (const tab of ["need", "mention", "assigned"] as const) {
      const listed = items.filter(
        (item) => inTab(item, tab) && item.unread,
      ).length;
      expect(counts[tab], tab).toBe(listed);
    }
  });

  it("follows the unread toggle on the open tab only", () => {
    const withRead = inboxTabCounts(items, "assigned", false).assigned;
    const unreadOnly = inboxTabCounts(items, "assigned", true).assigned;
    expect(withRead).toBe(
      items.filter((item) => inTab(item, "assigned")).length,
    );
    expect(unreadOnly).toBe(
      items.filter((item) => inTab(item, "assigned") && item.unread).length,
    );
    expect(inboxTabCounts(items, "assigned", false).mention).toBe(
      inboxTabCounts(items, "all", true).mention,
    );
  });

  it("lets the host's totals raise a count only past the loaded rows", () => {
    expect(inboxTabCounts([], "all", true, { mention: 6 }).mention).toBe(6);
    expect(inboxTabCounts(items, "all", true, { need: 0 }).need).toBe(
      inboxTabCounts(items, "all", true).need,
    );
  });
});

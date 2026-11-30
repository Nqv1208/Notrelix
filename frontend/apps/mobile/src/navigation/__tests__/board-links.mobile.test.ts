import { describe, expect, it } from "vitest";
import { boardWebUrl, itemWebUrl } from "../board-links";

describe("board web links", () => {
  it("builds the board, setup, automation and sharing addresses", () => {
    const base = "https://app.notrelix.me/workspaces/ws-1/boards/b-1";
    expect(boardWebUrl("https://app.notrelix.me", "ws-1", "b-1")).toBe(base);
    expect(
      boardWebUrl("https://app.notrelix.me/", "ws-1", "b-1", "settings"),
    ).toBe(`${base}/settings`);
    expect(
      boardWebUrl("https://app.notrelix.me", "ws-1", "b-1", "automation"),
    ).toBe(`${base}/settings?section=automations`);
    expect(
      boardWebUrl("https://app.notrelix.me", "ws-1", "b-1", "sharing"),
    ).toBe(`${base}/settings?section=sharing`);
  });

  it("builds an item address and escapes ids", () => {
    expect(itemWebUrl("https://a.test", "w s", "b/1", "i-9")).toBe(
      "https://a.test/workspaces/w%20s/boards/b%2F1/items/i-9",
    );
  });
});

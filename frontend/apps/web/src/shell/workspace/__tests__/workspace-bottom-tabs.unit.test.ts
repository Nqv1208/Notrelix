import { describe, expect, it } from "vitest";
import { bottomTabFor } from "../workspace-bottom-tabs";

describe("bottomTabFor", () => {
  it("shows the bar on the four tab roots and nowhere deeper", () => {
    expect(bottomTabFor({ section: "home" })).toBe("home");
    expect(bottomTabFor({ section: "my-work" })).toBe("my-work");
    expect(bottomTabFor({ section: "inbox" })).toBe("inbox");
    expect(bottomTabFor({ section: "chat" })).toBe("chat");
    expect(bottomTabFor({ section: "chat", channelId: "c1" })).toBeNull();
    expect(bottomTabFor({ section: "board", boardId: "b1" })).toBeNull();
    expect(bottomTabFor({ section: "reports" })).toBeNull();
    expect(bottomTabFor(null)).toBeNull();
  });
});

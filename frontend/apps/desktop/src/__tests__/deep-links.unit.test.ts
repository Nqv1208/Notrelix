import { describe, expect, it, vi } from "vitest";

const listen = vi.hoisted(() => vi.fn());
vi.mock("@tauri-apps/api/event", () => ({ listen }));

import { DEEP_LINK_EVENT, onDeepLink } from "../deep-links";

describe("onDeepLink", () => {
  it("hands the event payload to the handler and returns the unsubscribe", async () => {
    const unlisten = vi.fn();
    let registered: ((event: { payload: string }) => void) | undefined;
    listen.mockImplementation(async (_name, callback) => {
      registered = callback;
      return unlisten;
    });
    const handler = vi.fn();

    const stop = await onDeepLink(handler);
    registered?.({ payload: "notrelix://open/board/1" });

    expect(listen).toHaveBeenCalledWith(DEEP_LINK_EVENT, expect.any(Function));
    expect(DEEP_LINK_EVENT).toBe("deep-link");
    expect(handler).toHaveBeenCalledWith("notrelix://open/board/1");
    expect(stop).toBe(unlisten);
  });
});

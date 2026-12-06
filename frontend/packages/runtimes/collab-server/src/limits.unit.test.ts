import { describe, expect, it } from "vitest";
import * as Y from "yjs";
import { ConnectionGuard, LIMITS } from "./limits";
import {
  awarenessMessage,
  syncMessage,
  updateMessage,
} from "./testing/messages";

const docUpdate = (text: string) => {
  const d = new Y.Doc();
  d.getText("t").insert(0, text);
  return Y.encodeStateAsUpdate(d);
};
const ctx = (readOnly = false, docBytes = 0) => ({
  readOnly,
  docBytes: () => docBytes,
});

describe("ConnectionGuard", () => {
  it("allows a normal update", () => {
    const g = new ConnectionGuard();
    expect(g.check(updateMessage("p", docUpdate("hi")), ctx()).action).toBe(
      "allow",
    );
  });

  it("drops a live update over 256 KiB as a bad message", () => {
    const g = new ConnectionGuard();
    const big = new Uint8Array(LIMITS.maxLiveUpdateBytes + 1);
    const v = g.check(updateMessage("p", big), ctx());
    expect(v).toMatchObject({ action: "drop", kind: "oversize" });
  });

  it("closes with 1008 after 3 bad messages", () => {
    const g = new ConnectionGuard();
    const garbage = updateMessage(
      "p",
      new Uint8Array([255, 255, 255, 1, 2, 3]),
    );
    expect(g.check(garbage, ctx()).action).toBe("drop");
    expect(g.check(garbage, ctx()).action).toBe("drop");
    expect(g.check(garbage, ctx())).toMatchObject({
      action: "close",
      code: 1008,
      kind: "too-many-bad",
    });
  });

  it("applies a 50/s rate with a burst of 200", () => {
    let now = 0;
    const g = new ConnectionGuard(() => now);
    const msg = updateMessage("p", docUpdate("x"));
    for (let i = 0; i < LIMITS.burst; i++)
      expect(g.check(msg, ctx()).action).toBe("allow");
    expect(g.check(msg, ctx())).toMatchObject({
      action: "close",
      code: 1008,
      kind: "rate",
    });
    const g2 = new ConnectionGuard(() => now);
    for (let i = 0; i < LIMITS.burst; i++) g2.check(msg, ctx());
    now += 1000; // 50 tokens refill
    expect(g2.check(msg, ctx()).action).toBe("allow");
  });

  it("closes a read-only connection that sends a non-empty update, but not an empty step 2", () => {
    const g = new ConnectionGuard();
    expect(
      g.check(updateMessage("p", docUpdate("w")), ctx(true)),
    ).toMatchObject({ action: "close", code: 1008, kind: "viewer-write" });
    const empty = syncMessage("p", 1, Y.encodeStateAsUpdate(new Y.Doc()));
    expect(new ConnectionGuard().check(empty, ctx(true)).action).toBe("allow");
  });

  it("drops awareness from a read-only connection without closing it", () => {
    const g = new ConnectionGuard();
    expect(
      g.check(awarenessMessage("p", new Uint8Array([0])), ctx(true)),
    ).toMatchObject({ action: "drop", kind: "viewer-awareness" });
  });

  it("refuses an update that pushes the document beyond 8 MiB", () => {
    const g = new ConnectionGuard();
    const v = g.check(
      updateMessage("p", docUpdate("x")),
      ctx(false, LIMITS.maxDocBytes),
    );
    expect(v).toMatchObject({
      action: "close",
      code: 1009,
      reason: "page too large to edit live",
      kind: "page-too-large",
    });
  });
});

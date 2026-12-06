import { afterEach, beforeEach, describe, expect, it } from "vitest";
import * as Y from "yjs";
import { createDotnetClient } from "./dotnet";
import { loadPage, Semaphore } from "./loader";
import { StubDotnet } from "./testing/stub-dotnet";

let stub: StubDotnet;
beforeEach(async () => {
  stub = new StubDotnet();
  await stub.start();
});
afterEach(() => stub.stop());
const api = () =>
  createDotnetClient({
    baseUrl: stub.url,
    serviceToken: stub.token,
    timeoutMs: 1000,
  });
const log = { info() {}, warn() {}, error() {} };

/** Seeds a Y.Text so the test does not depend on the editor schema. */
const buildSeed = (blocks: unknown[]) => {
  const d = new Y.Doc();
  for (const b of blocks) d.getArray("blocks").push([String(b)]);
  return Y.encodeStateAsUpdate(d);
};

describe("loadPage", () => {
  it("seeds a page without CRDT state and stores the snapshot with upToSeq=0", async () => {
    stub.page("p1", { seed: ["a", "b"] });
    const r = await loadPage({
      api: api(),
      pageId: "p1",
      userId: "u1",
      buildSeed,
      log,
    });
    const d = new Y.Doc();
    Y.applyUpdate(d, r.update);
    expect(d.getArray("blocks").toJSON()).toEqual(["a", "b"]);
    expect(stub.callsTo("POST", "/snapshot")[0]!.query.get("upToSeq")).toBe(
      "0",
    );
  });

  it("two concurrent seeders produce exactly one copy of each block (409 reload)", async () => {
    stub.page("p1", { seed: ["a", "b"] });
    const [r1, r2] = await Promise.all([
      loadPage({ api: api(), pageId: "p1", userId: "u1", buildSeed, log }),
      loadPage({ api: api(), pageId: "p1", userId: "u2", buildSeed, log }),
    ]);
    for (const r of [r1, r2]) {
      const d = new Y.Doc();
      Y.applyUpdate(d, r.update);
      expect(d.getArray("blocks").toJSON()).toEqual(["a", "b"]);
    }
    expect(stub.pages.get("p1")!.snapshot).toBeDefined();
  });

  it("applies the snapshot and the updates after it, and reports row counters", async () => {
    const base = new Y.Doc();
    base.getText("t").insert(0, "hello");
    const snapshot = Y.encodeStateAsUpdate(base);
    const next = new Y.Doc();
    Y.applyUpdate(next, snapshot);
    let u!: Uint8Array;
    next.once("update", (x: Uint8Array) => (u = x));
    next.getText("t").insert(5, " world");
    stub.page("p1", {
      snapshot: { bytes: snapshot, seq: 4 },
      updates: [{ seq: 5, bytes: u, actors: [] }],
    });
    const r = await loadPage({
      api: api(),
      pageId: "p1",
      userId: "u1",
      buildSeed,
      log,
    });
    const d = new Y.Doc();
    Y.applyUpdate(d, r.update);
    expect(d.getText("t").toString()).toBe("hello world");
    expect(r).toMatchObject({
      epoch: 1,
      snapshotSeq: 4,
      contiguousSeq: 5,
      rowsSinceSnapshot: 1,
    });
  });

  it("404 from state means no access", async () => {
    await expect(
      loadPage({ api: api(), pageId: "missing", userId: "u1", buildSeed, log }),
    ).rejects.toBeTruthy();
  });
});

describe("Semaphore", () => {
  it("runs at most N at once and queues the rest", async () => {
    const s = new Semaphore(2);
    let active = 0,
      peak = 0;
    const job = () =>
      s.run(async () => {
        active++;
        peak = Math.max(peak, active);
        await new Promise((r) => setTimeout(r, 10));
        active--;
      });
    await Promise.all(Array.from({ length: 7 }, job));
    expect(peak).toBe(2);
  });
});

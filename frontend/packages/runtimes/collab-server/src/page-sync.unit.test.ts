import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import * as Y from "yjs";
import { createMetrics } from "./metrics";
import { PageSync } from "./page-sync";
import { createDotnetClient } from "./dotnet";
import { StubDotnet } from "./testing/stub-dotnet";

let stub: StubDotnet;
const silent = { info() {}, warn() {}, error() {} };

function setup(over: { rows?: number } = {}) {
  const doc = new Y.Doc();
  const onEpoch = vi.fn();
  const sync = new PageSync({
    pageId: "p1",
    epoch: 1,
    contiguousSeq: 0,
    snapshotSeq: 0,
    rowsSinceSnapshot: over.rows ?? 0,
    bytesSinceSnapshot: 0,
    api: createDotnetClient({
      baseUrl: stub.url,
      serviceToken: stub.token,
      timeoutMs: 1000,
    }),
    metrics: createMetrics(),
    log: silent,
    actingUser: () => "u1",
    snapshotState: () => Y.encodeStateAsUpdate(doc),
    onEpochMismatch: onEpoch,
  });
  const type = (text: string, user: string) => {
    let update!: Uint8Array;
    const h = (u: Uint8Array) => (update = u);
    doc.once("update", h);
    doc.getText("t").insert(0, text);
    sync.record(update, user);
  };
  return { sync, doc, onEpoch, type };
}

beforeEach(async () => {
  stub = new StubDotnet();
  await stub.start();
  stub.page("p1");
  vi.useFakeTimers({ toFake: ["setTimeout", "clearTimeout", "Date"] });
});
afterEach(async () => {
  vi.useRealTimers();
  await stub.stop();
});

describe("PageSync batching", () => {
  it("merges many updates into one POST per second and keeps all actors, last contributor first header", async () => {
    const { sync, type } = setup();
    type("a", "u1");
    type("b", "u2");
    type("c", "u3");
    await vi.advanceTimersByTimeAsync(1000);
    await sync.idle();
    const posts = stub.callsTo("POST", "/updates");
    expect(posts).toHaveLength(1);
    expect(posts[0]!.headers["x-collab-actors"]).toBe("u1,u2,u3");
    expect(posts[0]!.headers["x-collab-user"]).toBe("u3");
    // the merged row replays to the same text
    const check = new Y.Doc();
    Y.applyUpdate(check, new Uint8Array(posts[0]!.body));
    expect(check.getText("t").toString()).toBe("cba");
    type("d", "u1");
    await vi.advanceTimersByTimeAsync(500);
    expect(stub.callsTo("POST", "/updates")).toHaveLength(1); // not before the second elapsed
    await vi.advanceTimersByTimeAsync(600);
    await sync.idle();
    expect(stub.callsTo("POST", "/updates")).toHaveLength(2);
  });

  it("retries with backoff and keeps the buffer when .NET answers 500", async () => {
    const { sync, type } = setup();
    stub.failNext.set("/updates", 500);
    type("a", "u1");
    await vi.advanceTimersByTimeAsync(1000);
    await sync.idle();
    expect(stub.callsTo("POST", "/updates")).toHaveLength(1);
    await vi.advanceTimersByTimeAsync(5000);
    await sync.idle();
    expect(stub.callsTo("POST", "/updates")).toHaveLength(2);
    expect(stub.pages.get("p1")!.updates).toHaveLength(1);
  });

  it("calls onEpochMismatch and stops on 409", async () => {
    const { sync, type, onEpoch } = setup();
    stub.pages.get("p1")!.epoch = 2;
    type("a", "u1");
    await vi.advanceTimersByTimeAsync(1000);
    await sync.idle();
    expect(onEpoch).toHaveBeenCalledOnce();
    await vi.advanceTimersByTimeAsync(10_000);
    expect(stub.callsTo("POST", "/updates")).toHaveLength(1);
  });

  it("closeNow flushes immediately and writes a snapshot with upToSeq = last seq", async () => {
    const { sync, type } = setup();
    type("a", "u1");
    await sync.closeNow();
    const snap = stub.callsTo("POST", "/snapshot")[0]!;
    expect(snap.query.get("upToSeq")).toBe("1");
    expect(stub.pages.get("p1")!.snapshot?.seq).toBe(1);
  });
});

describe("compaction", () => {
  it("snapshots once live rows since the last snapshot exceed 200", async () => {
    const { sync, type } = setup({ rows: 199 });
    type("a", "u1");
    await vi.advanceTimersByTimeAsync(1000);
    await sync.idle();
    expect(stub.callsTo("POST", "/snapshot")).toHaveLength(0); // 200 is not more than 200
    type("b", "u1");
    await vi.advanceTimersByTimeAsync(1000);
    await sync.idle();
    expect(stub.callsTo("POST", "/snapshot")).toHaveLength(1);
  });

  it("does not claim a seq written by another instance (non contiguous)", async () => {
    const { sync, type } = setup();
    stub.pages
      .get("p1")!
      .updates.push({ seq: 1, bytes: new Uint8Array([0, 0]), actors: [] }); // foreign row
    type("a", "u1");
    await sync.closeNow();
    expect(stub.callsTo("POST", "/snapshot")).toHaveLength(0); // got seq 2, but 1 was never seen: claim nothing
  });
});

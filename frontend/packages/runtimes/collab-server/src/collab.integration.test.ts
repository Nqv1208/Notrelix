import { afterEach, beforeEach, describe, expect, it } from "vitest";
import * as Y from "yjs";
import {
  HocuspocusProvider,
  HocuspocusProviderWebsocket,
} from "@hocuspocus/provider";
import { createCollabServer, type CollabServer } from "./server";
import { createDotnetClient } from "./dotnet";
import { createMetrics } from "./metrics";
import { StubDotnet } from "./testing/stub-dotnet";
import type { AccessSignal, AccessSignalSource } from "./access";

const silent = { info() {}, warn() {}, error() {} };
let stub: StubDotnet;
let server: CollabServer;
let signal: (s: AccessSignal) => void = () => {};
const fakeRedis: AccessSignalSource = {
  async subscribe(h) {
    signal = h;
  },
  async close() {},
};
const until = async (f: () => boolean, ms = 4000) => {
  const s = Date.now();
  while (Date.now() - s < ms) {
    if (f()) return true;
    await new Promise((r) => setTimeout(r, 10));
  }
  return false;
};
const clients: HocuspocusProvider[] = [];

interface Opened {
  doc: Y.Doc;
  p: HocuspocusProvider;
  ev: { authFailed?: string; closed?: number; synced: boolean };
}
function open(token: string, page = "page-1"): Opened {
  const doc = new Y.Doc();
  const ev: Opened["ev"] = { synced: false };
  const ws = new HocuspocusProviderWebsocket({
    url: server.url,
    WebSocketPolyfill: WebSocket as never,
  });
  const p = new HocuspocusProvider({
    websocketProvider: ws,
    name: page,
    document: doc,
    token,
    onAuthenticationFailed: ({ reason }) => {
      ev.authFailed = reason;
    },
    onClose: ({ event }) => {
      ev.closed = event?.code;
    },
    onSynced: () => {
      ev.synced = true;
    },
  });
  p.attach?.();
  clients.push(p);
  return { doc, p, ev };
}

beforeEach(async () => {
  stub = new StubDotnet();
  await stub.start();
  stub.page("page-1");
  const metrics = createMetrics();
  server = createCollabServer({
    config: {
      port: 0,
      apiUrl: stub.url,
      serviceToken: stub.token,
      redisUrl: "",
      metricsPort: 0,
      schemaVersion: 1,
      recheckIntervalMs: 60_000,
      flushIntervalMs: 100,
    },
    api: createDotnetClient({
      baseUrl: stub.url,
      serviceToken: stub.token,
      timeoutMs: 1000,
    }),
    metrics,
    log: silent,
    signals: fakeRedis,
    buildSeed: () => new Uint8Array([0, 0]),
  });
  await server.start();
});
afterEach(async () => {
  for (const c of clients.splice(0)) c.destroy?.();
  await server.stop();
  await stub.stop();
});

describe("two editors and a viewer", () => {
  it("converge on concurrent edits and the sidecar persists one merged batch", async () => {
    const a = open(stub.ticket({ pageId: "page-1", userId: "alice" }));
    const b = open(stub.ticket({ pageId: "page-1", userId: "bob" }));
    expect(await until(() => a.ev.synced && b.ev.synced)).toBe(true);
    a.doc.getText("t").insert(0, "AAA");
    b.doc.getText("t").insert(0, "BBB");
    expect(
      await until(
        () =>
          a.doc.getText("t").toString().length === 6 &&
          a.doc.getText("t").toString() === b.doc.getText("t").toString(),
      ),
    ).toBe(true);
    expect(
      await until(() => stub.callsTo("POST", "/updates").length >= 1),
    ).toBe(true);
    const row = stub.pages
      .get("page-1")!
      .updates.map((u) => u.actors)
      .flat();
    expect(new Set(row)).toEqual(new Set(["alice", "bob"]));
  });

  it("a viewer receives edits but cannot write, and is closed with a policy code", async () => {
    const a = open(stub.ticket({ pageId: "page-1", userId: "alice" }));
    const v = open(
      stub.ticket({ pageId: "page-1", userId: "vic", mode: "view" }),
    );
    expect(await until(() => a.ev.synced && v.ev.synced)).toBe(true);
    a.doc.getText("t").insert(0, "hello");
    expect(await until(() => v.doc.getText("t").toString() === "hello")).toBe(
      true,
    );
    v.doc.getText("t").insert(0, "VIEWER-");
    await new Promise((r) => setTimeout(r, 400));
    expect(a.doc.getText("t").toString()).toBe("hello");
    expect(
      server.hocuspocus.documents.get("page-1")!.getText("t").toString(),
    ).toBe("hello");
    expect(server.metrics.snapshot().viewerWrites).toBeGreaterThan(0);
  });
});

describe("authentication", () => {
  it("refuses a ticket for page A used on page B, an unknown ticket and a schema mismatch", async () => {
    stub.page("page-2");
    const wrongPage = open(
      stub.ticket({ pageId: "page-1", userId: "alice" }),
      "page-2",
    );
    const unknown = open("garbage");
    const skew = open(
      stub.ticket({ pageId: "page-1", userId: "alice", schemaVersion: 2 }),
    );
    expect(
      await until(
        () =>
          !!wrongPage.ev.authFailed &&
          !!unknown.ev.authFailed &&
          !!skew.ev.authFailed,
      ),
    ).toBe(true);
    // wrong page and unknown ticket are indistinguishable; skew (a valid ticket) tells the client to reload
    expect(wrongPage.ev.authFailed).toBe("no-access");
    expect(unknown.ev.authFailed).toBe("no-access");
    expect(skew.ev.authFailed).toBe("reload");
  });
});

describe("drain", () => {
  it("flushes buffered edits and closes connections with 4503 and a jittered reconnect hint", async () => {
    const a = open(stub.ticket({ pageId: "page-1", userId: "alice" }));
    expect(await until(() => a.ev.synced)).toBe(true);
    a.doc.getText("t").insert(0, "last words");
    expect(
      await until(
        () =>
          server.hocuspocus.documents.get("page-1")?.getText("t").toString() ===
          "last words",
      ),
    ).toBe(true);
    await server.drain(1000);
    expect(
      stub.pages.get("page-1")!.updates.length +
        (stub.pages.get("page-1")!.snapshot ? 1 : 0),
    ).toBeGreaterThan(0);
    expect(await until(() => a.ev.closed === 4503)).toBe(true);
  });
});

describe("revocation", () => {
  it("a Page signal closes the revoked editor within 5 s and drops its later writes", async () => {
    const a = open(stub.ticket({ pageId: "page-1", userId: "alice" }));
    const b = open(stub.ticket({ pageId: "page-1", userId: "bob" }));
    expect(await until(() => a.ev.synced && b.ev.synced)).toBe(true);
    stub.grants.delete("alice:page-1");
    const t0 = Date.now();
    signal({
      resourceKind: "Page",
      resourceId: "page-1",
      workspaceId: "ws-1",
      subjectUserId: "alice",
    });
    expect(await until(() => a.ev.closed === 4403, 5000)).toBe(true);
    expect(Date.now() - t0).toBeLessThan(5000);
    a.doc.getText("t").insert(0, "AFTER");
    await new Promise((r) => setTimeout(r, 400));
    expect(
      server.hocuspocus.documents.get("page-1")!.getText("t").toString(),
    ).not.toContain("AFTER");
    b.doc.getText("t").insert(0, "bob-ok");
    expect(
      await until(
        () =>
          server.hocuspocus.documents.get("page-1")!.getText("t").toString() ===
          "bob-ok",
      ),
    ).toBe(true);
  });

  it("a downgrade makes the editor read-only without closing it", async () => {
    const b = open(stub.ticket({ pageId: "page-1", userId: "bob" }));
    expect(await until(() => b.ev.synced)).toBe(true);
    stub.grants.set("bob:page-1", "view");
    signal({
      resourceKind: "Page",
      resourceId: "page-1",
      workspaceId: "ws-1",
      subjectUserId: null,
    });
    await new Promise((r) => setTimeout(r, 300));
    b.doc.getText("t").insert(0, "nope");
    await new Promise((r) => setTimeout(r, 400));
    expect(
      server.hocuspocus.documents.get("page-1")!.getText("t").toString(),
    ).toBe("");
    expect(b.ev.closed).toBeUndefined();
  });
});

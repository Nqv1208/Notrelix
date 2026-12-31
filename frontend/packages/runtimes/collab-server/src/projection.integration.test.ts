import { afterEach, beforeEach, describe, expect, it } from "vitest";
import * as Y from "yjs";
import {
  HocuspocusProvider,
  HocuspocusProviderWebsocket,
} from "@hocuspocus/provider";
import { createCollabServer, type CollabServer } from "./server";
import { createDotnetClient } from "./dotnet";
import { createMetrics } from "./metrics";
import { COLLAB_FRAGMENT, seedUpdateFromWire } from "./schema";
import { StubDotnet } from "./testing/stub-dotnet";

const silent = { info() {}, warn() {}, error() {} };
const BLOCK = "11111111-1111-4111-8111-111111111111";
let stub: StubDotnet;
const servers: CollabServer[] = [];
const clients: HocuspocusProvider[] = [];

async function startServer(): Promise<CollabServer> {
  const server = createCollabServer({
    config: {
      port: 0,
      apiUrl: stub.url,
      serviceToken: stub.token,
      redisUrl: "",
      metricsPort: 0,
      schemaVersion: 1,
      recheckIntervalMs: 60_000,
      flushIntervalMs: 50,
      projectIntervalMs: 80,
    },
    api: createDotnetClient({
      baseUrl: stub.url,
      serviceToken: stub.token,
      timeoutMs: 1000,
    }),
    metrics: createMetrics(),
    log: silent,
    buildSeed: (blocks) => seedUpdateFromWire(blocks as never),
  });
  await server.start();
  servers.push(server);
  return server;
}

const until = async (f: () => boolean, ms = 5000) => {
  const s = Date.now();
  while (Date.now() - s < ms) {
    if (f()) return true;
    await new Promise((r) => setTimeout(r, 10));
  }
  return false;
};

function open(server: CollabServer, userId: string, doc = new Y.Doc()) {
  const ev = { synced: false };
  const p = new HocuspocusProvider({
    websocketProvider: new HocuspocusProviderWebsocket({
      url: server.url,
      WebSocketPolyfill: WebSocket as never,
    }),
    name: "page-1",
    document: doc,
    token: stub.ticket({ pageId: "page-1", userId }),
    onSynced: () => {
      ev.synced = true;
    },
  });
  p.attach?.();
  clients.push(p);
  return { doc, p, ev };
}

const text = (doc: Y.Doc) =>
  (doc.getXmlFragment(COLLAB_FRAGMENT).get(0) as Y.XmlElement).get(
    0,
  ) as Y.XmlText;
const projected = () =>
  JSON.stringify(stub.pages.get("page-1")!.projection?.blocks ?? []);

beforeEach(async () => {
  stub = new StubDotnet();
  await stub.start();
  stub.page("page-1", {
    seed: [
      {
        id: BLOCK,
        type: "Text",
        content: { v: 1, runs: [{ text: "seed", marks: [] }] },
        properties: {},
        position: "a0",
        version: 1,
      },
    ],
  });
});
afterEach(async () => {
  for (const c of clients.splice(0)) c.destroy?.();
  for (const s of servers.splice(0)) await s.stop();
  await stub.stop();
});

describe("block rows follow the shared document", () => {
  it("keeps the edits of two people, one of them offline for a while", async () => {
    const server = await startServer();
    const a = open(server, "alice");
    const b = open(server, "bob");
    expect(await until(() => a.ev.synced && b.ev.synced)).toBe(true);

    // Bob's copy leaves the network, both keep typing, Bob comes back.
    b.p.destroy();
    text(a.doc).insert(0, "A-");
    text(b.doc).insert(text(b.doc).length, "-B");
    open(server, "bob", b.doc);

    expect(
      await until(
        () =>
          projected().includes("A-seed-B") &&
          String(text(a.doc)) === "A-seed-B",
      ),
    ).toBe(true);
    expect(stub.pages.get("page-1")!.projection!.blocks).toHaveLength(1);
  });

  it("survives a restart of the collab server", async () => {
    const first = await startServer();
    const a = open(first, "alice");
    expect(await until(() => a.ev.synced)).toBe(true);
    text(a.doc).insert(0, "kept ");
    expect(await until(() => projected().includes("kept seed"))).toBe(true);
    a.p.destroy();
    await first.stop();
    servers.splice(0);

    const b = open(await startServer(), "bob");
    expect(await until(() => b.ev.synced)).toBe(true);
    expect(String(text(b.doc))).toBe("kept seed");
  });

  it("two instances of one page lose nothing", async () => {
    const one = await startServer();
    const two = await startServer();
    const a = open(one, "alice");
    expect(await until(() => a.ev.synced)).toBe(true);
    const b = open(two, "bob");
    expect(await until(() => b.ev.synced)).toBe(true);

    text(a.doc).insert(0, "one ");
    expect(
      await until(() => stub.pages.get("page-1")!.updates.length >= 1),
    ).toBe(true);
    text(b.doc).insert(text(b.doc).length, " two");

    // The second instance reads the first one's log before it writes rows.
    expect(await until(() => projected().includes("one seed two"))).toBe(true);
    expect(await until(() => String(text(b.doc)) === "one seed two")).toBe(
      true,
    );
  });
});

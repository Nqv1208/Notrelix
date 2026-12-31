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
const BLOCK = "aaaaaaaa-1111-4111-8111-111111111111";
const ELSEWHERE = "bbbbbbbb-2222-4222-8222-222222222222";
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

function open(
  server: CollabServer,
  userId: string,
  doc = new Y.Doc(),
  mode: "edit" | "view" = "edit",
) {
  const ev = { synced: false };
  const p = new HocuspocusProvider({
    websocketProvider: new HocuspocusProviderWebsocket({
      url: server.url,
      WebSocketPolyfill: WebSocket as never,
    }),
    name: "page-1",
    document: doc,
    token: stub.ticket({ pageId: "page-1", userId, mode }),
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

/** A second paragraph typed by a client, with the block id it says it has. */
function addParagraph(doc: Y.Doc, id: string, words: string) {
  const node = new Y.XmlElement("paragraph");
  node.setAttribute("blockId", id);
  node.insert(0, [new Y.XmlText(words)]);
  doc.getXmlFragment(COLLAB_FRAGMENT).push([node]);
}
const rows = () =>
  (stub.pages.get("page-1")!.projection?.blocks ?? []).map((b) => b.id);
const idsOf = (doc: Y.Doc) =>
  doc
    .getXmlFragment(COLLAB_FRAGMENT)
    .toArray()
    .map((n) => (n as Y.XmlElement).getAttribute("blockId"));

describe("who the rows are written as", () => {
  it("follows the editor although a viewer opened the page first", async () => {
    const server = await startServer();
    const viewer = open(server, "vic", new Y.Doc(), "view");
    expect(await until(() => viewer.ev.synced)).toBe(true);
    const a = open(server, "alice");
    expect(await until(() => a.ev.synced)).toBe(true);

    text(a.doc).insert(0, "typed ");
    expect(await until(() => projected().includes("typed seed"))).toBe(true);
  });

  it("goes on after the person who opened the page lost it", async () => {
    const server = await startServer();
    const opener = open(server, "olga");
    expect(await until(() => opener.ev.synced)).toBe(true);
    const a = open(server, "alice");
    expect(await until(() => a.ev.synced)).toBe(true);
    stub.grants.delete("olga:page-1");

    text(a.doc).insert(0, "still ");
    expect(await until(() => projected().includes("still seed"))).toBe(true);
  });
});

describe("text of someone who lost the right", () => {
  it("is not stored under another editor, and the document reloads", async () => {
    const server = await startServer();
    const a = open(server, "alice");
    const b = open(server, "bob");
    expect(await until(() => a.ev.synced && b.ev.synced)).toBe(true);
    stub.grants.delete("bob:page-1");

    text(b.doc).insert(0, "revoked ");

    expect(await until(() => !server.hocuspocus.documents.has("page-1"))).toBe(
      true,
    );
    const stored = stub.pages.get("page-1")!.updates;
    expect(stored.flatMap((u) => u.actors)).not.toContain("bob");
    expect(stored).toHaveLength(0);
    expect(projected()).not.toContain("revoked");
  });
});

describe("block ids", () => {
  it("gives a repeated id a new one that survives a restart and a second instance", async () => {
    const one = await startServer();
    const two = await startServer();
    const a = open(one, "alice");
    expect(await until(() => a.ev.synced)).toBe(true);
    addParagraph(a.doc, BLOCK, "split");

    expect(await until(() => rows().length === 2)).toBe(true);
    const ids = rows();
    expect(new Set(ids).size).toBe(2);

    const b = open(two, "bob");
    expect(await until(() => b.ev.synced)).toBe(true);
    expect(idsOf(b.doc)).toEqual(ids);
  });

  it("renames an id that only differs in case, and one that is no GUID", async () => {
    const server = await startServer();
    const a = open(server, "alice");
    expect(await until(() => a.ev.synced)).toBe(true);
    addParagraph(a.doc, BLOCK.toUpperCase(), "upper");
    addParagraph(a.doc, "not-an-id", "odd");

    expect(await until(() => rows().length === 3)).toBe(true);
    expect(new Set(rows().map((id) => id.toLowerCase())).size).toBe(3);
    expect(rows()).not.toContain("not-an-id");
    expect(rows()).not.toContain(BLOCK.toUpperCase());
  });

  it("never drops a block whose id another page holds", async () => {
    const server = await startServer();
    const a = open(server, "alice");
    expect(await until(() => a.ev.synced)).toBe(true);
    stub.foreign.add(ELSEWHERE);
    addParagraph(a.doc, ELSEWHERE, "pasted");

    expect(await until(() => rows().length === 2)).toBe(true);
    expect(projected()).toContain("pasted");
    expect(rows()).not.toContain(ELSEWHERE);
    expect(await until(() => idsOf(a.doc).join() === rows().join())).toBe(true);
  });
});

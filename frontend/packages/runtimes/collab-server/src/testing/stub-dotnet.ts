import { createServer, type IncomingMessage, type Server } from "node:http";
import type { AddressInfo } from "node:net";
import type { Authorization } from "../dotnet";

export interface StubCall {
  method: string;
  path: string;
  query: URLSearchParams;
  headers: IncomingMessage["headers"];
  body: Buffer;
}

interface StubPage {
  epoch: number;
  snapshot?: { bytes: Uint8Array; seq: number };
  updates: { seq: number; bytes: Uint8Array; actors: string[] }[];
  seed: unknown[] | null;
  projection?: { seq: number; blocks: { id: string; type?: string }[] };
}

/** An in-process stand-in for the .NET internal collab contract. */
export class StubDotnet {
  token = "stub-service-token";
  tickets = new Map<string, Authorization>();
  pages = new Map<string, StubPage>();
  /** `${userId}:${pageId}` -> mode; a recheck reads it. */
  grants = new Map<string, "edit" | "view">();
  private admitted = new Set<string>();
  /** Block ids another page holds. */
  foreign = new Set<string>();
  calls: StubCall[] = [];
  /** Delay (ms) before answering authorize; for timeout tests. */
  authorizeDelayMs = 0;
  /** Force a status for the next call whose path matches. */
  failNext = new Map<string, number>();
  private server?: Server;
  url = "";

  page(id: string, init: Partial<StubPage> = {}): StubPage {
    const page: StubPage = { epoch: 1, updates: [], seed: null, ...init };
    this.pages.set(id, page);
    return page;
  }

  ticket(
    auth: Partial<Authorization> & { pageId: string; userId: string },
  ): string {
    const full: Authorization = {
      accountId: "acc-1",
      workspaceId: "ws-1",
      mode: "edit",
      epoch: this.pages.get(auth.pageId)?.epoch ?? 1,
      displayName: auth.userId,
      color: "#336699",
      schemaVersion: 1,
      ...auth,
    };
    const ticket = `t-${this.tickets.size}-${auth.userId}`;
    this.tickets.set(ticket, full);
    this.grants.set(`${full.userId}:${full.pageId}`, full.mode);
    this.admitted.add(`${full.userId}:${full.pageId}`);
    return ticket;
  }

  callsTo(method: string, pathPart: string): StubCall[] {
    return this.calls.filter(
      (c) => c.method === method && c.path.includes(pathPart),
    );
  }

  async start(): Promise<void> {
    this.server = createServer((req, res) => {
      const chunks: Buffer[] = [];
      req.on("data", (c: Buffer) => chunks.push(c));
      req.on("end", () => {
        void this.handle(req, res, Buffer.concat(chunks));
      });
    });
    await new Promise<void>((r) => this.server!.listen(0, "127.0.0.1", r));
    this.url = `http://127.0.0.1:${(this.server.address() as AddressInfo).port}`;
  }

  async stop(): Promise<void> {
    this.server?.closeAllConnections();
    await new Promise<void>((r) => this.server?.close(() => r()));
  }

  private async handle(
    req: IncomingMessage,
    res: import("node:http").ServerResponse,
    body: Buffer,
  ) {
    const url = new URL(req.url ?? "/", "http://stub");
    const call = {
      method: req.method ?? "GET",
      path: url.pathname,
      query: url.searchParams,
      headers: req.headers,
      body,
    };
    this.calls.push(call);
    const send = (
      status: number,
      payload?: unknown | Buffer,
      type?: string,
    ) => {
      res.statusCode = status;
      if (payload === undefined) return res.end();
      if (Buffer.isBuffer(payload)) {
        res.setHeader("content-type", type ?? "application/octet-stream");
        return res.end(payload);
      }
      res.setHeader("content-type", "application/json");
      return res.end(JSON.stringify(payload));
    };
    if (req.headers.authorization !== `Bearer ${this.token}`) return send(401);
    for (const [part, status] of this.failNext) {
      if (url.pathname.includes(part)) {
        this.failNext.delete(part);
        return send(status, { title: "forced" });
      }
    }
    const json = () => JSON.parse(body.toString("utf8") || "{}");
    const m =
      /^\/internal\/collab\/pages\/([^/]+)\/(state|snapshot|updates|projection)$/.exec(
        url.pathname,
      );

    if (url.pathname === "/internal/collab/authorize") {
      if (this.authorizeDelayMs)
        await new Promise((r) => setTimeout(r, this.authorizeDelayMs));
      const auth = this.tickets.get(json().ticket);
      return auth ? send(200, auth) : send(404, { title: "Not found" });
    }
    if (url.pathname === "/internal/collab/recheck") {
      const { pageId, userIds } = json() as {
        pageId: string;
        userIds: string[];
      };
      const revoked: string[] = [];
      const downgraded: string[] = [];
      for (const u of userIds) {
        const g = this.grants.get(`${u}:${pageId}`);
        if (!g) revoked.push(u);
        else if (g === "view") downgraded.push(u);
      }
      return send(200, { revoked, downgraded });
    }
    if (!m) return send(404);
    const [, pageId, kind] = m as unknown as [string, string, string];
    const page = this.pages.get(pageId);
    if (!page) return send(404);
    // As the real API: the acting person needs the page, and writing it needs edit.
    const who = `${String(req.headers["x-collab-user"])}:${pageId}`;
    const grant = this.grants.get(who);
    // Someone who was let in and then removed; unit tests name people freely.
    if (!grant && this.admitted.has(who)) return send(404);
    if (
      grant === "view" &&
      req.method === "POST" &&
      (kind === "updates" || kind === "projection")
    )
      return send(403);
    const epoch = Number(url.searchParams.get("epoch"));
    const last = page.updates.at(-1)?.seq ?? page.snapshot?.seq ?? 0;
    if (kind === "state" && req.method === "GET") {
      return send(200, {
        epoch: page.epoch,
        snapshotSeq: page.snapshot?.seq ?? 0,
        lastSeq: last,
        lastProjectedSeq: page.projection?.seq ?? 0,
        hasSnapshot: !!page.snapshot,
        seed: page.seed && !page.snapshot ? { blocks: page.seed } : null,
      });
    }
    if (epoch !== page.epoch) return send(409, { title: "epoch" });
    if (kind === "projection" && req.method === "POST") {
      const blocks = json().blocks as { id: string; type?: string }[];
      const refused = blocks
        .map((b) => b.id)
        .filter((id) => this.foreign.has(id));
      page.projection = {
        seq: Number(url.searchParams.get("seq")),
        blocks: blocks.filter((b) => !refused.includes(b.id)),
      };
      return send(200, { refused });
    }
    if (kind === "snapshot" && req.method === "GET") {
      return page.snapshot
        ? send(200, Buffer.from(page.snapshot.bytes))
        : send(404);
    }
    if (kind === "snapshot" && req.method === "POST") {
      const upTo = Number(url.searchParams.get("upToSeq"));
      if (upTo === 0 && page.snapshot) return send(409, { title: "seeded" });
      if (page.snapshot && upTo < page.snapshot.seq)
        return send(409, { title: "stale" });
      page.snapshot = { bytes: new Uint8Array(body), seq: upTo };
      page.updates = page.updates.filter((u) => u.seq > upTo);
      return send(204);
    }
    if (kind === "updates" && req.method === "GET") {
      const after = Number(url.searchParams.get("afterSeq") ?? 0);
      const frames = page.updates
        .filter((u) => u.seq > after)
        .map((u) => {
          const f = Buffer.alloc(4 + u.bytes.length);
          f.writeUInt32BE(u.bytes.length, 0);
          f.set(u.bytes, 4);
          return f;
        });
      res.setHeader("X-Collab-Last-Seq", String(last));
      return send(200, Buffer.concat(frames));
    }
    if (kind === "updates" && req.method === "POST") {
      if (body.length > 1024 * 1024) return send(413);
      const seq = last + 1;
      page.updates.push({
        seq,
        bytes: new Uint8Array(body),
        actors: String(req.headers["x-collab-actors"] ?? "")
          .split(",")
          .filter(Boolean),
      });
      return send(200, { seq });
    }
    return send(404);
  }
}

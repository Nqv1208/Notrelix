export interface Authorization {
  pageId: string;
  userId: string;
  accountId: string;
  workspaceId: string;
  mode: "edit" | "view";
  epoch: number;
  displayName: string;
  color: string;
  schemaVersion: number;
}

export interface PageState {
  epoch: number;
  snapshotSeq: number;
  lastSeq: number;
  lastProjectedSeq: number;
  hasSnapshot: boolean;
  seed: { blocks: unknown[] } | null;
}

export class DotnetHttpError extends Error {
  constructor(
    readonly status: number,
    what: string,
  ) {
    super(`${what} failed with ${status}`);
  }
}

export interface DotnetApi {
  authorize(ticket: string): Promise<Authorization | null>;
  recheck(
    pageId: string,
    userIds: string[],
  ): Promise<{ revoked: string[]; downgraded: string[]; epoch?: number }>;
  postProjection(
    pageId: string,
    epoch: number,
    seq: number,
    blocks: unknown[],
    userId: string,
  ): Promise<{ refused: string[]; unwritten: string[] }>;
  getState(pageId: string, userId: string): Promise<PageState>;
  getSnapshot(
    pageId: string,
    epoch: number,
    userId: string,
  ): Promise<Uint8Array | null>;
  getUpdates(
    pageId: string,
    epoch: number,
    afterSeq: number,
    userId: string,
  ): Promise<{ frames: Uint8Array[]; lastSeq: number }>;
  postUpdates(
    pageId: string,
    epoch: number,
    body: Uint8Array,
    userId: string,
    actors: string[],
  ): Promise<{ seq: number }>;
  postSnapshot(
    pageId: string,
    epoch: number,
    upToSeq: number,
    body: Uint8Array,
    userId: string,
  ): Promise<void>;
}

export interface DotnetClientOptions {
  baseUrl: string;
  serviceToken: string;
  timeoutMs?: number;
  fetch?: typeof fetch;
}

const isString = (v: unknown): v is string =>
  typeof v === "string" && v.length > 0;

function parseAuthorization(b: unknown): Authorization | null {
  if (!b || typeof b !== "object") return null;
  const o = b as Record<string, unknown>;
  if (
    !isString(o.pageId) ||
    !isString(o.userId) ||
    !isString(o.workspaceId) ||
    (o.mode !== "edit" && o.mode !== "view") ||
    !Number.isInteger(o.epoch) ||
    !Number.isInteger(o.schemaVersion) ||
    typeof o.displayName !== "string" ||
    typeof o.color !== "string"
  )
    return null;
  return {
    pageId: o.pageId,
    userId: o.userId,
    accountId: String(o.accountId ?? ""),
    workspaceId: o.workspaceId,
    mode: o.mode,
    epoch: o.epoch as number,
    displayName: o.displayName,
    color: o.color,
    schemaVersion: o.schemaVersion as number,
  };
}

export function createDotnetClient(opts: DotnetClientOptions): DotnetApi {
  const doFetch = opts.fetch ?? fetch;
  const timeout = opts.timeoutMs ?? 5000;
  const base = opts.baseUrl.replace(/\/+$/, "");
  const enc = encodeURIComponent;

  const call = (
    path: string,
    init: {
      method?: string;
      body?: BodyInit;
      json?: unknown;
      user?: string;
      actors?: string[];
    } = {},
  ) => {
    const headers: Record<string, string> = {
      authorization: `Bearer ${opts.serviceToken}`,
    };
    if (init.user) headers["x-collab-user"] = init.user;
    if (init.actors) headers["x-collab-actors"] = init.actors.join(",");
    let body = init.body;
    if (init.json !== undefined) {
      headers["content-type"] = "application/json";
      body = JSON.stringify(init.json);
    } else if (body) headers["content-type"] = "application/octet-stream";
    return doFetch(`${base}${path}`, {
      method: init.method ?? "GET",
      headers,
      body,
      signal: AbortSignal.timeout(timeout),
    });
  };
  const ok = (res: Response, what: string) => {
    if (!res.ok) throw new DotnetHttpError(res.status, what);
    return res;
  };
  const page = (id: string) => `/internal/collab/pages/${enc(id)}`;
  const copy = (b: Uint8Array) => new Uint8Array(b).buffer as ArrayBuffer;

  return {
    async authorize(ticket) {
      try {
        const res = await call("/internal/collab/authorize", {
          method: "POST",
          json: { ticket },
        });
        if (res.status !== 200) return null;
        return parseAuthorization(await res.json());
      } catch {
        return null; // fail closed: timeout, network error, bad body
      }
    },
    async recheck(pageId, userIds) {
      const res = ok(
        await call("/internal/collab/recheck", {
          method: "POST",
          json: { pageId, userIds },
        }),
        "recheck",
      );
      const b = (await res.json()) as {
        revoked?: string[];
        downgraded?: string[];
        epoch?: number | null;
      };
      return {
        revoked: b.revoked ?? [],
        downgraded: b.downgraded ?? [],
        ...(typeof b.epoch === "number" ? { epoch: b.epoch } : {}),
      };
    },
    async postProjection(pageId, epoch, seq, blocks, userId) {
      const res = ok(
        await call(`${page(pageId)}/projection?epoch=${epoch}&seq=${seq}`, {
          method: "POST",
          json: { blocks },
          user: userId,
        }),
        "post projection",
      );
      const b = (await res.json()) as {
        refused?: string[];
        unwritten?: string[];
      };
      return { refused: b.refused ?? [], unwritten: b.unwritten ?? [] };
    },
    async getState(pageId, userId) {
      return (await ok(
        await call(`${page(pageId)}/state`, { user: userId }),
        "state",
      ).json()) as PageState;
    },
    async getSnapshot(pageId, epoch, userId) {
      const res = await call(`${page(pageId)}/snapshot?epoch=${epoch}`, {
        user: userId,
      });
      if (res.status === 404) return null;
      return new Uint8Array(await ok(res, "snapshot").arrayBuffer());
    },
    async getUpdates(pageId, epoch, afterSeq, userId) {
      const res = ok(
        await call(
          `${page(pageId)}/updates?epoch=${epoch}&afterSeq=${afterSeq}`,
          { user: userId },
        ),
        "updates",
      );
      const buf = new Uint8Array(await res.arrayBuffer());
      const view = new DataView(buf.buffer, buf.byteOffset, buf.byteLength);
      const frames: Uint8Array[] = [];
      for (let at = 0; at < buf.length;) {
        if (at + 4 > buf.length)
          throw new Error("truncated update frame header");
        const len = view.getUint32(at, false);
        if (at + 4 + len > buf.length)
          throw new Error("truncated update frame");
        frames.push(buf.subarray(at + 4, at + 4 + len));
        at += 4 + len;
      }
      return {
        frames,
        lastSeq: Number(res.headers.get("x-collab-last-seq") ?? 0),
      };
    },
    async postUpdates(pageId, epoch, body, userId, actors) {
      const res = ok(
        await call(`${page(pageId)}/updates?epoch=${epoch}`, {
          method: "POST",
          body: copy(body),
          user: userId,
          actors,
        }),
        "post updates",
      );
      return { seq: ((await res.json()) as { seq: number }).seq };
    },
    async postSnapshot(pageId, epoch, upToSeq, body, userId) {
      ok(
        await call(
          `${page(pageId)}/snapshot?epoch=${epoch}&upToSeq=${upToSeq}`,
          { method: "POST", body: copy(body), user: userId },
        ),
        "post snapshot",
      );
    },
  };
}

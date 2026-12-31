import Redis from "ioredis";
import { removeAwarenessStates, type Awareness } from "y-protocols/awareness";
import type { DotnetApi } from "./dotnet";
import type { Logger } from "./log";
import type { Metrics } from "./metrics";

export interface AccessSignal {
  resourceKind: string;
  resourceId: string;
  workspaceId: string;
  subjectUserId: string | null;
}

export interface AccessSignalSource {
  subscribe(handler: (signal: AccessSignal) => void): Promise<void>;
  close(): Promise<void>;
}

export const ACCESS_PATTERN = "notrelix:realtime:workspace:*:access";

export function parseAccessSignal(raw: string): AccessSignal | null {
  try {
    const o = JSON.parse(raw) as Record<string, unknown>;
    if (typeof o.resourceKind !== "string" || typeof o.resourceId !== "string")
      return null;
    return {
      resourceKind: o.resourceKind,
      resourceId: o.resourceId,
      workspaceId: typeof o.workspaceId === "string" ? o.workspaceId : "",
      subjectUserId:
        typeof o.subjectUserId === "string" ? o.subjectUserId : null,
    };
  } catch {
    return null;
  }
}

export function createRedisSignalSource(
  url: string,
  log: Logger,
): AccessSignalSource {
  let redis: Redis | undefined;
  return {
    async subscribe(handler) {
      redis = new Redis(url, { maxRetriesPerRequest: null });
      redis.on("error", (e) => log.warn("redis error", { message: e.message }));
      redis.on("pmessage", (_pattern, _channel, message) => {
        const signal = parseAccessSignal(message);
        if (signal) handler(signal);
      });
      // Not awaited: a Redis outage must not block start; the 30 s recheck is the backstop.
      redis
        .psubscribe(ACCESS_PATTERN)
        .catch((e: Error) =>
          log.warn("redis subscribe failed", { message: e.message }),
        );
    },
    async close() {
      redis?.disconnect();
    },
  };
}

interface ConnLike {
  readOnly: boolean;
  context: { userId: string; workspaceId?: string; mode?: string };
  close(event?: { code?: number; reason?: string }): void;
  webSocket: { close(code?: number, reason?: string): void };
}
interface DocLike {
  name: string;
  awareness?: Awareness;
  connections: Map<ConnLike, { clients: Set<number> }>;
}

/** Proved primitive: stop accepting writes first, then close the document, then the socket. */
export function revokeConnection(conn: ConnLike): void {
  conn.readOnly = true;
  conn.close({ code: 4403, reason: "no-access" });
  try {
    conn.webSocket.close(4403, "no-access");
  } catch {
    /* already closed */
  }
}

/** Edit lowered to view: read-only, presence removed, socket stays open. */
export function downgradeConnection(
  conn: ConnLike,
  doc: DocLike | undefined,
): void {
  conn.readOnly = true;
  const clients = doc?.connections.get(conn)?.clients;
  if (doc?.awareness && clients?.size)
    removeAwarenessStates(doc.awareness, [...clients], "downgrade");
}

const MAX_RECHECK_USERS = 200;

export class AccessController {
  private chains = new Map<string, Promise<void>>();
  private timer?: ReturnType<typeof setInterval>;
  private api: DotnetApi;

  constructor(
    private o: {
      documents: () => Map<string, DocLike>;
      api: DotnetApi;
      metrics: Metrics;
      log: Logger;
      /** The shared document was reset on the server: this copy is stale. */
      onEpoch?: (pageId: string, epoch: number) => void;
    },
  ) {
    this.api = o.api;
  }

  start(intervalMs: number): void {
    this.timer = setInterval(() => void this.recheckAll(), intervalMs);
    this.timer.unref?.();
  }

  stop(): void {
    if (this.timer) clearInterval(this.timer);
    this.timer = undefined;
  }

  async recheckAll(): Promise<void> {
    await Promise.all(
      [...this.o.documents().keys()].map((id) => this.recheckPage(id)),
    );
  }

  /** One batched call per page, serialised per page. */
  recheckPage(pageId: string, onlyUsers?: string[]): Promise<void> {
    const prev = this.chains.get(pageId) ?? Promise.resolve();
    const next = prev.then(() => this.run(pageId, onlyUsers));
    this.chains.set(pageId, next);
    void next.finally(() => {
      if (this.chains.get(pageId) === next) this.chains.delete(pageId);
    });
    return next;
  }

  async handleSignal(s: AccessSignal): Promise<void> {
    const subject = s.subjectUserId ? [s.subjectUserId] : undefined;
    const jobs: Promise<void>[] = [];
    if (s.resourceKind === "Page") {
      for (const name of this.o.documents().keys()) {
        if (name.toLowerCase() === s.resourceId.toLowerCase())
          jobs.push(this.recheckPage(name, subject));
      }
    } else if (s.resourceKind === "Workspace") {
      const ws = (s.workspaceId || s.resourceId).toLowerCase();
      for (const [name, doc] of this.o.documents()) {
        const inWorkspace = [...doc.connections.keys()].some(
          (c) => c.context.workspaceId?.toLowerCase() === ws,
        );
        if (inWorkspace) jobs.push(this.recheckPage(name, subject));
      }
    }
    await Promise.all(jobs);
  }

  private async run(pageId: string, onlyUsers?: string[]): Promise<void> {
    const doc = this.o.documents().get(pageId);
    if (!doc) return;
    const conns = [...doc.connections.keys()].filter(
      (c) => !onlyUsers || onlyUsers.includes(c.context.userId),
    );
    const userIds = [...new Set(conns.map((c) => c.context.userId))];
    for (let i = 0; i < userIds.length; i += MAX_RECHECK_USERS) {
      const chunk = userIds.slice(i, i + MAX_RECHECK_USERS);
      try {
        const { revoked, downgraded, epoch } = await this.api.recheck(
          pageId,
          chunk,
        );
        for (const c of conns) {
          if (!chunk.includes(c.context.userId)) continue;
          if (revoked.includes(c.context.userId)) {
            revokeConnection(c);
            this.o.metrics.count("forcedCloses", { reason: "revoked" });
          } else if (downgraded.includes(c.context.userId) && !c.readOnly) {
            downgradeConnection(c, doc);
            this.o.metrics.count("forcedCloses", { reason: "downgraded" });
          }
        }
        if (epoch !== undefined) this.o.onEpoch?.(pageId, epoch);
      } catch (e) {
        // A failed recheck must not revoke anyone; the next tick tries again.
        this.o.log.warn("recheck failed", {
          pageId,
          message: (e as Error).message,
        });
      }
    }
  }
}

import { OutgoingMessage, Server, type Connection } from "@hocuspocus/server";
import * as Y from "yjs";
import { AccessController, type AccessSignalSource } from "./access";
import { rewriteAwareness } from "./awareness";
import type { CollabConfig } from "./config";
import type { DotnetApi } from "./dotnet";
import { ConnectionGuard, LIMITS, MSG_NOOP, messageTypeOffset } from "./limits";
import { loadPage, Semaphore } from "./loader";
import { renameBlockIds, wireBlocksOf } from "./schema";
import type { Logger } from "./log";
import type { Metrics } from "./metrics";
import { PageSync } from "./page-sync";

export const WS_PATH = "/collab";
/** Origin of changes read back from the store: already stored, never appended again. */
const STORED = "stored";
const LOAD_CONCURRENCY = 20;

interface Ctx {
  userId: string;
  displayName: string;
  color: string;
  mode: "edit" | "view";
  workspaceId: string;
  epoch: number;
  guard: ConnectionGuard;
}

interface PageEntry {
  sync: PageSync;
  /** Estimated state bytes; recomputed near the cap. */
  bytes: number;
}

export interface CollabServerDeps {
  config: CollabConfig;
  api: DotnetApi;
  metrics: Metrics;
  log: Logger;
  signals?: AccessSignalSource;
  buildSeed: (blocks: unknown[]) => Uint8Array;
}

/** Uniform refusal: the client learns "no-access", never why. */
function refusal(reason = "no-access"): Error {
  return Object.assign(new Error(""), { reason });
}

export function createCollabServer(deps: CollabServerDeps) {
  const { config, api, metrics, log } = deps;
  const pages = new Map<string, PageEntry>();
  const loads = new Semaphore(LOAD_CONCURRENCY);
  let draining = false;

  const server = new Server({
    port: config.port,
    quiet: true,
    stopOnSignals: false,
    websocketOptions: { maxPayload: LIMITS.maxDocBytes },

    async onUpgrade({ request, socket }) {
      const path = new URL(request.url ?? "/", "http://x").pathname;
      if (draining || path !== WS_PATH) {
        socket.destroy();
        throw undefined; // swallowed by Hocuspocus: the upgrade is simply not handled
      }
    },

    async onAuthenticate({ token, documentName, connectionConfig }) {
      const auth = await api.authorize(token);
      if (!auth) {
        metrics.count("authFailures", { reason: "refused" });
        throw refusal();
      }
      if (auth.pageId.toLowerCase() !== documentName.toLowerCase()) {
        metrics.count("authFailures", { reason: "page-mismatch" });
        throw refusal();
      }
      if (auth.schemaVersion !== config.schemaVersion) {
        metrics.count("authFailures", { reason: "schema-skew" });
        throw refusal("reload");
      }
      const open = pages.get(documentName);
      if (open && auth.epoch > open.sync.epoch) {
        closeDocument(documentName, 4409, "reload");
        throw refusal("reload");
      }
      connectionConfig.readOnly = auth.mode === "view";
      const ctx: Ctx = {
        userId: auth.userId,
        displayName: auth.displayName,
        color: auth.color,
        mode: auth.mode,
        workspaceId: auth.workspaceId,
        epoch: auth.epoch,
        guard: new ConnectionGuard(),
      };
      return ctx;
    },

    async onLoadDocument({ context, documentName, document }) {
      const ctx = context as Ctx;
      return loads.run(async () => {
        let loaded;
        try {
          loaded = await loadPage({
            api,
            pageId: documentName,
            userId: ctx.userId,
            buildSeed: deps.buildSeed,
            log,
          });
        } catch (e) {
          log.warn("document load failed", {
            pageId: documentName,
            message: (e as Error).message,
          });
          throw refusal();
        }
        if (loaded.update.length > LIMITS.maxDocBytes) {
          metrics.count("oversize");
          throw refusal("page too large to edit live");
        }
        const sync = new PageSync({
          pageId: documentName,
          epoch: loaded.epoch,
          contiguousSeq: loaded.contiguousSeq,
          snapshotSeq: loaded.snapshotSeq,
          rowsSinceSnapshot: loaded.rowsSinceSnapshot,
          bytesSinceSnapshot: loaded.bytesSinceSnapshot,
          api,
          metrics,
          log,
          actingUser: () => ctx.userId,
          snapshotState: () => Y.encodeStateAsUpdate(document),
          editors: () =>
            [...document.connections.keys()]
              .filter((c) => !c.readOnly)
              .map((c) => (c.context as Ctx).userId),
          readers: () =>
            [...document.connections.keys()].map(
              (c) => (c.context as Ctx).userId,
            ),
          rename: (refused) =>
            renameBlockIds(document, refused, {
              source: "local",
              context: STORED,
            }),
          applyStored: (update) =>
            Y.applyUpdate(document, update, {
              source: "local",
              context: STORED,
            }),
          blocks: () => wireBlocksOf(document),
          projectedSeq: loaded.projectedSeq,
          projectIntervalMs: config.projectIntervalMs,
          flushIntervalMs: config.flushIntervalMs,
          onEpochMismatch: () => closeDocument(documentName, 4409, "reload"),
          onTooLarge: () =>
            closeDocument(documentName, 1009, "page too large to edit live"),
        });
        pages.set(documentName, { sync, bytes: loaded.update.length });
        return loaded.update;
      });
    },

    async beforeHandleMessage({
      connection,
      context,
      update,
      documentName,
      document,
    }) {
      const ctx = context as Ctx;
      const entry = pages.get(documentName);
      const verdict = ctx.guard.check(update, {
        // A view ticket that writes is abuse (close); an editor downgraded mid-session
        // is only ignored by Hocuspocus, which answers the update with a failed sync status.
        readOnly: connection.readOnly && ctx.mode === "view",
        docBytes: () => {
          if (!entry) return 0;
          if (entry.bytes > LIMITS.maxDocBytes * 0.9)
            entry.bytes = Y.encodeStateAsUpdate(document).length;
          return entry.bytes;
        },
      });
      if (verdict.action === "allow") return;
      // Hocuspocus has no "skip this message" hook, so turn it into a no-op type.
      const at = messageTypeOffset(update);
      if (at >= 0) update[at] = MSG_NOOP;
      if (verdict.action === "drop") {
        if (verdict.kind === "viewer-awareness")
          metrics.count("viewerWrites", { kind: "awareness" });
        else {
          metrics.count("badMessages", { kind: verdict.kind });
          if (verdict.kind === "oversize") metrics.count("oversize");
          connection.send(
            new OutgoingMessage(connection.messageAddress)
              .writeSyncStatus(false)
              .toUint8Array(),
          );
        }
        return;
      }
      if (verdict.kind === "viewer-write")
        metrics.count("viewerWrites", { kind: "update" });
      if (verdict.kind === "page-too-large") metrics.count("oversize");
      if (verdict.kind === "too-many-bad")
        metrics.count("badMessages", { kind: "closed" });
      metrics.count("forcedCloses", { reason: verdict.kind });
      closeConnection(connection, verdict.code, verdict.reason);
    },

    async beforeHandleAwareness({
      states,
      removedClients,
      context,
      document,
      connection,
    }) {
      const ctx = context as Ctx | undefined;
      rewriteAwareness({
        states,
        removedClients,
        identity:
          ctx && connection
            ? {
                userId: ctx.userId,
                displayName: ctx.displayName,
                color: ctx.color,
                readOnly: connection.readOnly,
              }
            : undefined,
        ownerOf: (clientId) => {
          for (const [conn, { clients }] of document.connections) {
            if (clients.has(clientId)) return (conn.context as Ctx).userId;
          }
          return undefined;
        },
      });
    },

    async onChange({ documentName, update, context, transactionOrigin }) {
      const entry = pages.get(documentName);
      if (!entry) return;
      entry.bytes += update.length;
      if (
        (transactionOrigin as { context?: unknown } | null)?.context === STORED
      )
        return;
      entry.sync.record(update, (context as Ctx | undefined)?.userId);
    },

    async onDisconnect({ documentName, document }) {
      if (document.getConnectionsCount() === 0)
        await pages.get(documentName)?.sync.closeNow();
    },

    async beforeUnloadDocument({ documentName }) {
      // Never drop a document whose last batch has not been stored.
      if (pages.get(documentName)?.sync.hasPending) throw new Error("");
    },

    async afterUnloadDocument({ documentName }) {
      pages.get(documentName)?.sync.dispose();
      pages.delete(documentName);
    },
  });

  const hocuspocus = server.hocuspocus;

  function closeConnection(conn: Connection, code: number, reason: string) {
    conn.close({ code, reason });
    try {
      conn.webSocket.close(code, reason);
    } catch {
      /* already closed */
    }
  }

  function closeDocument(name: string, code: number, reason: string) {
    const doc = hocuspocus.documents.get(name);
    if (!doc) return;
    metrics.count("forcedCloses", { reason });
    for (const conn of [...doc.connections.keys()])
      closeConnection(conn, code, reason);
  }

  const access = new AccessController({
    documents: () => hocuspocus.documents as never,
    api,
    metrics,
    log,
    onEpoch: (pageId, epoch) => {
      const open = pages.get(pageId);
      if (open && epoch > open.sync.epoch)
        closeDocument(pageId, 4409, "reload");
    },
  });

  metrics.bindGauges({
    documents: () => hocuspocus.getDocumentsCount(),
    connections: () => hocuspocus.getConnectionsCount(),
    stateBytes: () => [...pages.values()].reduce((n, p) => n + p.bytes, 0),
    queueDepth: () => loads.waiting,
  });

  /** SIGTERM path: refuse new sockets, hint clients to reconnect with jitter, store everything. */
  async function drain(jitterMs = 5000) {
    draining = true;
    access.stop();
    for (const doc of hocuspocus.documents.values()) {
      for (const conn of [...doc.connections.keys()]) {
        closeConnection(
          conn,
          4503,
          `reconnect:${Math.floor(Math.random() * jitterMs)}`,
        );
        metrics.count("forcedCloses", { reason: "drain" });
      }
    }
    await Promise.all([...pages.values()].map((p) => p.sync.closeNow()));
  }

  return {
    hocuspocus,
    metrics,
    access,
    drain,
    get port(): number {
      return server.address.port;
    },
    get url(): string {
      return `ws://127.0.0.1:${server.address.port}${WS_PATH}`;
    },
    async start() {
      await server.listen();
      access.start(config.recheckIntervalMs);
      await deps.signals?.subscribe((s) => void access.handleSignal(s));
    },
    async stop() {
      await drain(0);
      await deps.signals?.close();
      await server.destroy();
    },
  };
}
export type CollabServer = ReturnType<typeof createCollabServer>;

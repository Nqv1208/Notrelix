import { createServer, type Server } from "node:http";
import { Counter, Gauge, Histogram, Registry } from "prom-client";

type CounterName =
  | "authFailures"
  | "viewerWrites"
  | "badMessages"
  | "forcedCloses"
  | "oversize"
  | "flushes"
  | "flushFailures"
  | "snapshots"
  | "projections"
  | "projectionFailures";

const COUNTERS: Record<CounterName, [string, string, string[]]> = {
  authFailures: [
    "collab_auth_failures_total",
    "Refused connections by reason class",
    ["reason"],
  ],
  viewerWrites: [
    "collab_viewer_write_attempts_total",
    "Document or awareness writes from read-only connections",
    ["kind"],
  ],
  badMessages: [
    "collab_bad_messages_total",
    "Messages rejected as bad",
    ["kind"],
  ],
  forcedCloses: [
    "collab_forced_closes_total",
    "Connections closed by the sidecar",
    ["reason"],
  ],
  oversize: [
    "collab_oversize_rejections_total",
    "Updates or documents refused for size",
    [],
  ],
  flushes: ["collab_flushes_total", "Merged batches stored", []],
  flushFailures: [
    "collab_flush_failures_total",
    "Batches that failed to store",
    [],
  ],
  snapshots: ["collab_snapshots_total", "Compaction snapshots stored", []],
  projections: ["collab_projections_total", "Block row refreshes", []],
  projectionFailures: [
    "collab_projection_failures_total",
    "Block row refreshes that failed",
    [],
  ],
};

export interface GaugeSources {
  documents: () => number;
  connections: () => number;
  stateBytes: () => number;
  queueDepth: () => number;
}

export function createMetrics() {
  const registry = new Registry();
  const counters = {} as Record<CounterName, Counter<string>>;
  const tally = {} as Record<CounterName, number>;
  for (const [key, [name, help, labelNames]] of Object.entries(COUNTERS) as [
    CounterName,
    [string, string, string[]],
  ][]) {
    counters[key] = new Counter({
      name,
      help,
      labelNames,
      registers: [registry],
    });
    tally[key] = 0;
  }
  const flushLatency = new Histogram({
    name: "collab_flush_latency_seconds",
    help: "Latency of storing one merged batch",
    buckets: [0.01, 0.05, 0.1, 0.25, 0.5, 1, 2.5, 5],
    registers: [registry],
  });
  return {
    registry,
    count(name: CounterName, labels: Record<string, string> = {}) {
      counters[name].inc(labels);
      tally[name] += 1;
    },
    observeFlush(seconds: number) {
      flushLatency.observe(seconds);
    },
    /** Plain numbers for tests and the health view; Prometheus has the labelled series. */
    snapshot: () => ({ ...tally }),
    bindGauges(src: GaugeSources) {
      const g = (name: string, help: string, fn: () => number) =>
        new Gauge({
          name,
          help,
          registers: [registry],
          collect() {
            this.set(fn());
          },
        });
      g("collab_open_documents", "Open documents", src.documents);
      g("collab_connections", "Open connections", src.connections);
      g(
        "collab_state_bytes",
        "Estimated in-memory document state bytes",
        src.stateBytes,
      );
      g("collab_queue_depth", "Documents waiting to load", src.queueDepth);
    },
  };
}
export type Metrics = ReturnType<typeof createMetrics>;

/** Private listener: /metrics and /healthz. Never published to the host. */
export async function startMetricsServer(
  metrics: Metrics,
  port: number,
): Promise<Server> {
  const server = createServer((req, res) => {
    if (req.url === "/healthz") {
      res.writeHead(200).end("ok");
      return;
    }
    if (req.url === "/metrics") {
      void metrics.registry.metrics().then((body) => {
        res
          .writeHead(200, { "content-type": metrics.registry.contentType })
          .end(body);
      });
      return;
    }
    res.writeHead(404).end();
  });
  await new Promise<void>((resolve) => server.listen(port, "0.0.0.0", resolve));
  return server;
}

import { createRedisSignalSource } from "./access";
import { loadConfig } from "./config";
import { createDotnetClient } from "./dotnet";
import { createLogger } from "./log";
import { createMetrics, startMetricsServer } from "./metrics";
import {
  COLLAB_SCHEMA_VERSION,
  getCollabSchema,
  seedUpdateFromWire,
} from "./schema";
import { createCollabServer } from "./server";
import type { BlockWireDto } from "@notrelix/docs-web/collab-schema";

const log = createLogger();

async function main() {
  const config = loadConfig(process.env, COLLAB_SCHEMA_VERSION);
  getCollabSchema(); // fail at start, not at the first page, if the schema cannot be built
  const metrics = createMetrics();
  const metricsServer = await startMetricsServer(metrics, config.metricsPort);
  const server = createCollabServer({
    config,
    metrics,
    log,
    api: createDotnetClient({
      baseUrl: config.apiUrl,
      serviceToken: config.serviceToken,
    }),
    signals: createRedisSignalSource(config.redisUrl, log),
    buildSeed: (blocks) => seedUpdateFromWire(blocks as BlockWireDto[]),
  });
  await server.start();
  log.info("collab server started", {
    port: server.port,
    metricsPort: config.metricsPort,
    schemaVersion: config.schemaVersion,
  });

  let stopping = false;
  const shutdown = async (signal: string) => {
    if (stopping) return;
    stopping = true;
    log.info("draining", { signal });
    const force = setTimeout(() => process.exit(1), 15_000);
    try {
      await server.stop();
      metricsServer.close();
    } finally {
      clearTimeout(force);
      process.exit(0);
    }
  };
  process.on("SIGTERM", () => void shutdown("SIGTERM"));
  process.on("SIGINT", () => void shutdown("SIGINT"));
}

main().catch((e: Error) => {
  log.error("collab server failed to start", { message: e.message });
  process.exit(1);
});

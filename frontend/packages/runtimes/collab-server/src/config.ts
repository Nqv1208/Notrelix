export interface CollabConfig {
  port: number;
  apiUrl: string;
  serviceToken: string;
  redisUrl: string;
  metricsPort: number;
  /** Must equal the value .NET mints into tickets. */
  schemaVersion: number;
  recheckIntervalMs: number;
  flushIntervalMs: number;
  /** How long after a stored batch the block rows are refreshed. */
  projectIntervalMs?: number;
}

function int(env: NodeJS.ProcessEnv, key: string, fallback: number): number {
  const raw = env[key];
  if (raw === undefined || raw === "") return fallback;
  const n = Number(raw);
  if (!Number.isInteger(n) || n < 0 || n > 65535 * 1000) {
    throw new Error(`${key} must be a non-negative integer`);
  }
  return n;
}

function required(env: NodeJS.ProcessEnv, key: string): string {
  const v = env[key];
  if (!v) throw new Error(`${key} is required`);
  return v;
}

/** Validated config; throws (the process refuses to start) when a required value is missing. */
export function loadConfig(
  env: NodeJS.ProcessEnv,
  schemaVersion: number,
): CollabConfig {
  const apiUrl = required(env, "COLLAB_API_URL");
  new URL(apiUrl);
  return {
    port: int(env, "COLLAB_PORT", 1234),
    apiUrl: apiUrl.replace(/\/+$/, ""),
    serviceToken: required(env, "COLLAB_SERVICE_TOKEN"),
    redisUrl: required(env, "COLLAB_REDIS_URL"),
    metricsPort: int(env, "COLLAB_METRICS_PORT", 9464),
    schemaVersion,
    recheckIntervalMs: 30_000,
    flushIntervalMs: 1_000,
  };
}

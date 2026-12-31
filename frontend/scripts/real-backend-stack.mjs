import { spawn } from "node:child_process";
import { randomBytes } from "node:crypto";
import net from "node:net";
import { fileURLToPath } from "node:url";
import path from "node:path";

const frontendDir = path.resolve(
  path.dirname(fileURLToPath(import.meta.url)),
  "..",
);
const repositoryDir = path.resolve(frontendDir, "..");
const composeFiles = [
  path.join(repositoryDir, "docker-compose.dev.yml"),
  path.join(frontendDir, "e2e/real/docker-compose.real-e2e.override.yml"),
];

// The web port is 5173 unless REAL_E2E_WEB_PORT says otherwise (5173 is often a dev server).
const webPort = process.env.REAL_E2E_WEB_PORT ?? "5173";
// The operator console is its own host on its own origin (its origin is in the backend's CORS list).
const operatorPort = process.env.REAL_E2E_OPERATOR_PORT ?? "5180";

// Every fixed port of this stack is below 32768. Linux takes the ports from there up to 60999 for outgoing connections, and one
// of those can hold a port between the check for free ports and the start of the container.
const oidcPort = process.env.REAL_E2E_OIDC_PORT ?? "28090";

// REAL_E2E_COLLAB=1 also starts the live co-editing sidecar and switches live editing on in the backend.
const withCollab = process.env.REAL_E2E_COLLAB === "1";

// Signs the payment provider's messages in this stack only: a new value for every run, so none is stored anywhere.
const stripeWebhookSecret =
  process.env.REAL_E2E_STRIPE_WEBHOOK_SECRET ?? randomBytes(32).toString("hex");

export const realBackend = {
  project: "notrelix-fe-real-e2e",
  apiUrl: "http://127.0.0.1:28000/api/v1",
  healthUrl: "http://127.0.0.1:28000/health/live",
  // The mail sink shares the backend's network, so its API is published on the backend's ports.
  mailUrl: "http://127.0.0.1:28025/api/v1/info",
  webPort,
  appUrl: `http://127.0.0.1:${webPort}`,
  stripeWebhookSecret,
  operatorPort,
  operatorUrl: `http://127.0.0.1:${operatorPort}`,
  operatorApiUrl: "http://127.0.0.1:28000/operator/v1",
  ports: [
    28432,
    28379,
    28672,
    28000,
    Number(oidcPort),
    Number(webPort),
    Number(operatorPort),
    ...(process.env.REAL_E2E_CALLS === "1" ? [7880, 7881] : []),
    ...(withCollab ? [28123] : []),
  ],
};

const composeEnv = {
  ...process.env,
  POSTGRES_PASSWORD:
    process.env.REAL_E2E_POSTGRES_PASSWORD ?? "real-e2e-postgres-password",
  REDIS_PASSWORD:
    process.env.REAL_E2E_REDIS_PASSWORD ?? "real-e2e-redis-password",
  NOTRELIX_APP_DB_PASSWORD:
    process.env.REAL_E2E_APP_DB_PASSWORD ?? "real-e2e-app-password",
  NOTRELIX_WORKER_DB_PASSWORD:
    process.env.REAL_E2E_WORKER_DB_PASSWORD ?? "real-e2e-worker-password",
  POSTGRES_PORT: "28432",
  REDIS_PORT: "28379",
  COLLAB_PORT: "28123",
  REAL_E2E_COLLAB_ENABLED: String(withCollab),
  BACKEND_PORT: "28000",
  REAL_E2E_OIDC_PORT: oidcPort,
  FRONTEND_PORT: webPort,
  REAL_E2E_WEB_PORT: webPort,
  FRONTEND_WEB_PORT: webPort,
  REAL_E2E_OPERATOR_PORT: operatorPort,
  REAL_E2E_STRIPE_WEBHOOK_SECRET: stripeWebhookSecret,
};

function run(command, args, options = {}) {
  return new Promise((resolve, reject) => {
    const child = spawn(command, args, {
      cwd: repositoryDir,
      env: composeEnv,
      stdio: "inherit",
      ...options,
    });
    child.once("error", reject);
    child.once("exit", (code, signal) => {
      if (code === 0) resolve();
      else reject(new Error(`${command} exited with ${code ?? signal}`));
    });
  });
}

function composeArgs(args) {
  return [
    "compose",
    "--project-name",
    realBackend.project,
    ...composeFiles.flatMap((file) => ["-f", file]),
    ...args,
  ];
}

export function compose(args) {
  return run("docker", composeArgs(args));
}

export async function assertPortsAvailable(ports = realBackend.ports) {
  const occupied = [];
  for (const port of ports) {
    const available = await new Promise((resolve) => {
      const server = net.createServer();
      server.unref();
      server.once("error", () => resolve(false));
      server.listen({ host: "127.0.0.1", port }, () => {
        server.close(() => resolve(true));
      });
    });
    if (!available) occupied.push(port);
  }
  if (occupied.length > 0) {
    throw new Error(`Real E2E requires free ports: ${occupied.join(", ")}`);
  }
}

export async function waitForUrl(url, timeoutMs = 180_000) {
  const deadline = Date.now() + timeoutMs;
  let lastError;
  while (Date.now() < deadline) {
    try {
      const response = await fetch(url);
      if (response.ok) return;
      lastError = new Error(`${url} returned ${response.status}`);
    } catch (error) {
      lastError = error;
    }
    await new Promise((resolve) => setTimeout(resolve, 1_000));
  }
  throw new Error(
    `Timed out waiting for ${url}: ${lastError?.message ?? "unknown error"}`,
  );
}

export function start(command, args, options = {}) {
  return spawn(command, args, {
    cwd: frontendDir,
    env: process.env,
    stdio: "inherit",
    detached: process.platform !== "win32",
    ...options,
  });
}

function signalGroup(child, signal) {
  const target = process.platform === "win32" ? child.pid : -child.pid;
  try {
    process.kill(target, signal);
  } catch (error) {
    // The group already ended (the child exits with its parent's signal).
    if (error.code !== "ESRCH") throw error;
  }
}

export async function stopProcess(child) {
  if (!child || child.exitCode !== null) return;
  signalGroup(child, "SIGTERM");
  await Promise.race([
    new Promise((resolve) => child.once("exit", resolve)),
    new Promise((resolve) => setTimeout(resolve, 5_000)),
  ]);
  if (child.exitCode === null) signalGroup(child, "SIGKILL");
}

// REAL_E2E_CALLS=1 also starts the LiveKit media plane (compose profile `calls`); the backend then needs
// CHAT_CALLS_MEDIA_PROVIDER=LiveKit and LIVEKIT_CLIENT_URL=ws://127.0.0.1:7880 in the environment.
const withCalls = process.env.REAL_E2E_CALLS === "1";
const profiles = [
  "--profile",
  "messaging",
  ...(withCalls ? ["--profile", "calls"] : []),
];

export async function down() {
  await compose([...profiles, "down", "-v", "--remove-orphans"]);
}

export async function up() {
  await compose([
    ...profiles,
    "up",
    "-d",
    "postgres",
    "redis",
    "rabbitmq",
    "oidc-mock",
    "backend",
    "mailpit",
    ...(withCalls ? ["livekit"] : []),
    ...(withCollab ? ["--build", "backend-collab"] : []),
  ]);
}

export async function logs() {
  await compose([
    "logs",
    "--no-color",
    "postgres",
    "redis",
    "rabbitmq",
    "oidc-mock",
    "backend",
    "mailpit",
    ...(withCalls ? ["livekit"] : []),
  ]);
}

export function runFrontend(command, args, options = {}) {
  return run(command, args, { cwd: frontendDir, env: process.env, ...options });
}

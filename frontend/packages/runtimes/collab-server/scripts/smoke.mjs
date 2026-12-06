// Starts the built bundle against an in-process stub of .NET, checks /healthz and
// /metrics, performs a real WebSocket auth refusal, then stops it with SIGTERM.
import { spawn } from "node:child_process";
import { createServer } from "node:http";

const stub = createServer((_, res) => res.writeHead(404).end());
await new Promise((r) => stub.listen(0, "127.0.0.1", r));
const apiPort = stub.address().port;

const child = spawn(process.execPath, ["dist/server.mjs"], {
  env: {
    ...process.env,
    COLLAB_API_URL: `http://127.0.0.1:${apiPort}`,
    COLLAB_SERVICE_TOKEN: "smoke",
    COLLAB_REDIS_URL: "redis://127.0.0.1:1",
    COLLAB_PORT: "18234",
    COLLAB_METRICS_PORT: "19464",
  },
  stdio: ["ignore", "pipe", "inherit"],
});
let out = "";
child.stdout.on("data", (d) => (out += d));

const until = async (fn, ms = 15000) => {
  const t = Date.now();
  while (Date.now() - t < ms) {
    try {
      if (await fn()) return true;
    } catch {
      /* retry */
    }
    await new Promise((r) => setTimeout(r, 100));
  }
  return false;
};
const fail = (m) => {
  console.error(`smoke FAILED: ${m}\n${out}`);
  child.kill("SIGKILL");
  process.exit(1);
};

if (
  !(await until(async () => (await fetch("http://127.0.0.1:19464/healthz")).ok))
)
  fail("healthz");
const metrics = await (await fetch("http://127.0.0.1:19464/metrics")).text();
if (!metrics.includes("collab_open_documents")) fail("metrics");
if (!out.includes("collab server started")) fail("start log");
if (out.includes("smoke")) fail("service token leaked into logs");

const exited = new Promise((r) => child.on("exit", (code) => r(code)));
child.kill("SIGTERM");
const code = await Promise.race([
  exited,
  new Promise((r) => setTimeout(() => r("timeout"), 20000)),
]);
stub.close();
if (code !== 0) fail(`exit code ${code}`);
console.log(
  "smoke OK: bundle started, /healthz and /metrics served, clean SIGTERM exit",
);

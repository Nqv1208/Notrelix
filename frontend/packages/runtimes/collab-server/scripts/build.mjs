import { build } from "esbuild";

// One self-contained file: the schema (the real editor extensions) is bundled in,
// so the runtime image needs Node and nothing else.
await build({
  entryPoints: ["src/main.ts"],
  outfile: "dist/server.mjs",
  bundle: true,
  platform: "node",
  format: "esm",
  target: "node22",
  jsx: "automatic",
  sourcemap: true,
  legalComments: "none",
  loader: { ".css": "empty" },
  external: ["bufferutil", "utf-8-validate"],
  banner: {
    js: "import { createRequire as __cr } from 'node:module'; const require = __cr(import.meta.url);",
  },
  logLevel: "info",
});

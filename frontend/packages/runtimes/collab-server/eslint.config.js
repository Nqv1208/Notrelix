import { defineConfig } from "eslint/config";
import baseConfig from "@notrelix/eslint-config";

const nodeGlobals = Object.fromEntries(
  ["process", "console", "setTimeout", "clearTimeout", "fetch", "URL"].map(
    (name) => [name, "readonly"],
  ),
);

export default defineConfig([
  {
    ignores: ["dist/**", "node_modules/**", ".turbo/**"],
  },
  ...baseConfig,
  {
    files: ["scripts/**/*.mjs"],
    languageOptions: { globals: nodeGlobals },
  },
]);

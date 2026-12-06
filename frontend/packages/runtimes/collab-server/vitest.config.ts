import { defineConfig } from "vitest/config";

export default defineConfig({
  test: {
    name: "collab-server",
    globals: true,
    environment: "node",
    include: ["src/**/*.{unit,integration}.test.ts"],
    testTimeout: 20_000,
  },
});

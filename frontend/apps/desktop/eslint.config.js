import { defineConfig } from "eslint/config";
import webConfig from "@notrelix/eslint-config/web";

export default defineConfig([
  { ignores: ["node_modules/**", ".turbo/**", "src-tauri/**"] },
  ...webConfig,
]);

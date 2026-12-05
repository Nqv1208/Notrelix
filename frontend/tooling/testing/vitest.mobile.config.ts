import { defineConfig } from "vitest/config";
import path from "node:path";

const LUCIDE_ICON = "lucide-react-native/icons/";

/** Each `lucide-react-native/icons/<file>` import becomes a named test stand-in. */
const lucideIconStub = {
  name: "lucide-icon-stub",
  enforce: "pre" as const,
  resolveId(id: string) {
    return id.startsWith(LUCIDE_ICON)
      ? `\0lucide:${id.slice(LUCIDE_ICON.length)}`
      : null;
  },
  load(id: string) {
    if (!id.startsWith("\0lucide:")) return null;
    const mock = path.resolve(__dirname, "lucide-react-native-mock.ts");
    return `import { makeIcon } from ${JSON.stringify(mock)};\nexport default makeIcon(${JSON.stringify(id.slice(8))});`;
  },
};

export default defineConfig({
  plugins: [lucideIconStub],
  root: path.resolve(__dirname, "../../"),
  test: {
    name: "mobile",
    globals: true,
    environment: "node",
    include: [
      "apps/mobile/**/*.mobile.test.{ts,tsx}",
      "packages/runtimes/mobile/**/*.mobile.test.{ts,tsx}",
      "packages/ui/mobile/**/*.mobile.test.{ts,tsx}",
      "packages/product/work-management/mobile/**/*.mobile.test.{ts,tsx}",
      "packages/product/docs/mobile/**/*.mobile.test.{ts,tsx}",
      "packages/product/automation/mobile/**/*.mobile.test.{ts,tsx}",
    ],
    exclude: ["**/node_modules/**", "**/dist/**", "**/.next/**"],
  },
  resolve: {
    // Longer specifiers first: the first matching alias wins.
    alias: {
      "@shopify/flash-list": path.resolve(__dirname, "flash-list-mock.ts"),
      "react-native-gesture-handler/ReanimatedSwipeable": path.resolve(
        __dirname,
        "gesture-handler-swipeable-mock.ts",
      ),
      "react-native-gesture-handler": path.resolve(
        __dirname,
        "gesture-handler-mock.ts",
      ),
      "react-native-reanimated": path.resolve(__dirname, "reanimated-mock.ts"),
      "react-native-worklets": path.resolve(__dirname, "worklets-mock.ts"),
      "react-native-svg": path.resolve(__dirname, "svg-mock.ts"),
      "react-native-safe-area-context": path.resolve(
        __dirname,
        "safe-area-mock.ts",
      ),
      "expo-haptics": path.resolve(__dirname, "haptics-mock.ts"),
      "react-native": path.resolve(__dirname, "react-native-mock.ts"),
    },
  },
});

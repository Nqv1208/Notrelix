/**
 * Rasterizes the Notrelix logo into the Expo app icons and splash, and writes
 * the splash/icon background colours from the design tokens into app.json.
 *
 * Run from frontend/: pnpm --filter @notrelix/app-mobile assets
 */
import { readFileSync, writeFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import sharp from "sharp";
import { resolveSemanticColors, toHex } from "@notrelix/ui-tokens";

const here = dirname(fileURLToPath(import.meta.url));
const root = join(here, "..");
const logo = readFileSync(
  join(root, "../../packages/ui/web/src/assets/logo.svg"),
);

const light = toHex(resolveSemanticColors("light", "blue")["surface-canvas"]!);
const dark = toHex(resolveSemanticColors("dark", "blue")["surface-canvas"]!);

/** The logo centred on a square transparent canvas, `fraction` of its side wide. */
async function mark(size: number, fraction: number): Promise<Buffer> {
  const width = Math.round(size * fraction);
  const resized = await sharp(logo, { density: 600 })
    .resize({ width })
    .png()
    .toBuffer();
  return sharp({
    create: {
      width: size,
      height: size,
      channels: 4,
      background: { r: 0, g: 0, b: 0, alpha: 0 },
    },
  })
    .composite([{ input: resized, gravity: "centre" }])
    .png()
    .toBuffer();
}

const out = (name: string) => join(root, "assets", name);

// iOS icon: opaque, logo on the canvas colour.
await sharp({
  create: { width: 1024, height: 1024, channels: 4, background: light },
})
  .composite([{ input: await mark(1024, 0.56) }])
  .flatten({ background: light })
  .png()
  .toFile(out("icon.png"));

// Android adaptive icon: transparent foreground inside the 66% safe zone.
await sharp(await mark(1024, 0.46)).toFile(out("adaptive-icon.png"));
// Splash and web favicon.
await sharp(await mark(1024, 0.6)).toFile(out("splash.png"));
await sharp({
  create: { width: 48, height: 48, channels: 4, background: light },
})
  .composite([{ input: await mark(48, 0.7) }])
  .png()
  .toFile(out("favicon.png"));

const appJsonPath = join(root, "app.json");
const app = JSON.parse(readFileSync(appJsonPath, "utf8"));
app.expo.android.adaptiveIcon.backgroundColor = light;
const splash = app.expo.plugins.find(
  (p: unknown) => Array.isArray(p) && p[0] === "expo-splash-screen",
);
splash[1].backgroundColor = light;
splash[1].dark = { image: "./assets/splash.png", backgroundColor: dark };
writeFileSync(appJsonPath, `${JSON.stringify(app, null, 2)}\n`);
console.log(`assets generated (canvas light ${light}, dark ${dark})`);

#!/usr/bin/env node
/**
 * Reads Mobile-canvas boards (`mob/<Name>.dc.html`, 390 x 844 artboards of the Design artifact), renders each one
 * in Chromium with the app's self-hosted Be Vietnam Pro, and writes the box tree of its screen (`.scr`), light and
 * dark, as JSON for `design-fidelity-mobile-admin.mock.e2e.spec.ts`. Reference tooling: it never ships.
 *
 * Usage: node extract-mobile-board.mjs <out.json> <Board.dc.html>...
 */
import { mkdtempSync, readFileSync, writeFileSync } from "node:fs";
import { createRequire } from "node:module";
import { fileURLToPath } from "node:url";
import { basename, dirname, join } from "node:path";
import { tmpdir } from "node:os";

const here = dirname(fileURLToPath(import.meta.url));
const require = createRequire(join(here, "../../../package.json"));
const { chromium } = require("@playwright/test");
const font = join(
  here,
  "../../../apps/web/node_modules/@fontsource/be-vietnam-pro/files",
);
const faces = [400, 500, 600, 700]
  .flatMap((w) =>
    ["latin", "vietnamese"].map(
      (s) =>
        `@font-face{font-family:'Be Vietnam Pro';font-weight:${w};src:url('file://${font}/be-vietnam-pro-${s}-${w}-normal.woff2') format('woff2');unicode-range:${s === "latin" ? "U+0000-00FF,U+0131,U+0152-0153,U+02BB-02BC,U+02C6,U+02DA,U+02DC,U+2000-206F,U+2074,U+20AC,U+2122,U+2191,U+2193,U+2212,U+2215,U+FEFF,U+FFFD" : "U+0102-0103,U+0110-0111,U+0128-0129,U+0168-0169,U+01A0-01A1,U+01AF-01B0,U+0300-0301,U+0303-0304,U+0308-0309,U+0323,U+0329,U+1EA0-1EF9,U+20AB"}}`,
    ),
  )
  .join("\n");

const [out, ...files] = process.argv.slice(2);
// The dump runs in the page: transpile the shared support file (the same function the specs run on the app).
const ts = require("typescript");
const src = ts
  .transpileModule(readFileSync(join(here, "../box-tree.ts"), "utf8"), {
    compilerOptions: { target: "ES2020", module: "ESNext" },
  })
  .outputText.replace("export function", "function");

const browser = await chromium.launch();
const result = {};
for (const file of files) {
  const html = readFileSync(file, "utf8");
  const [, style1] = html.match(/<helmet>([\s\S]*?)<\/helmet>/) ?? [];
  const styles = [...(style1 ?? "").matchAll(/<style>([\s\S]*?)<\/style>/g)]
    .map((m) => m[1])
    .join("\n");
  const body = html.slice(
    html.indexOf("</helmet>") + 9,
    html.indexOf("</x-dc>"),
  );
  const dir = mkdtempSync(join(tmpdir(), "mobile-board-"));
  const page0 = join(dir, "board.html");
  writeFileSync(
    page0,
    `<!doctype html><html lang="vi"><head><meta charset="utf-8"><style>${faces}\n${styles}</style></head><body style="margin:0">${body}</body></html>`,
  );
  const page = await browser.newPage({ viewport: { width: 390, height: 844 } });
  const name = basename(file).replace(/\.dc\.html$/, "");
  for (const dark of [false, true]) {
    await page.goto(`file://${page0}`);
    await page.evaluate((d) => {
      for (const s of document.querySelectorAll(".scr"))
        s.classList.toggle("dark", d);
    }, dark);
    await page.evaluate(() => document.fonts.ready);
    await page.waitForTimeout(200);
    const rows = await page.evaluate(
      ([code]) => {
        const f = new Function(`${code}; return dumpBoxTree(".scr");`);
        return f();
      },
      [src],
    );
    result[`${name}.${dark ? "dem" : "sang"}`] = rows.map((e) => [
      e.key,
      e.x,
      e.y,
      e.w,
      e.h,
      e.a,
      e.b,
      e.c,
    ]);
  }
  await page.close();
}
await browser.close();
writeFileSync(out, JSON.stringify(result));
console.log(`wrote ${Object.keys(result).length} boards to ${out}`);

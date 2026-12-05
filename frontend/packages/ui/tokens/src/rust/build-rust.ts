/**
 * @notrelix/ui-tokens — Rust emitter for the native desktop app.
 *
 * Produces `desktop/nx-ui/src/tokens.rs` from the same TypeScript token source as the CSS. Colours are the
 * light and dark appearances of the default accent, resolved and written as 0xRRGGBBAA. The file is generated;
 * regenerate with `pnpm --filter @notrelix/ui-tokens generate:rust`. A unit test and the desktop CI job fail
 * when the committed file drifts from this output.
 */

import { toSrgb, type Oklch } from "../color/oklch";
import { resolveSemanticColors } from "../color/theme";
import { durationMs } from "../motion";
import { radius, radiusRoles } from "../radius";
import { layout, sizes, space, spacing } from "../spacing";
import { fontSizeDense, fontSizeScale, textRoles } from "../typography";

export const RUST_TOKENS_PATH = "desktop/nx-ui/src/tokens.rs";

const snake = (value: string) => value.replace(/-/g, "_").toLowerCase();
const upper = (value: string) => snake(value).toUpperCase();
const px = (rem: number) => Number((rem * 16).toFixed(4));
const f = (n: number) => (Number.isInteger(n) ? `${n}.0` : `${n}`);

/** `4rem` or `9999px` to pixels. `calc()` values are evaluated for the one shape the source uses. */
function toPx(value: string): number {
  const calc = /^calc\(([\d.]+)rem \+ ([\d.]+)px\)$/.exec(value);
  if (calc) return px(Number(calc[1])) + Number(calc[2]);
  if (value.endsWith("rem")) return px(parseFloat(value));
  if (value.endsWith("px")) return parseFloat(value);
  throw new Error(`unsupported length: ${value}`);
}

function hex8(color: Oklch): string {
  const [r, g, b] = toSrgb(color).map((c) =>
    Math.round(Math.min(1, Math.max(0, c)) * 255),
  );
  const a = Math.round((color.alpha ?? 1) * 255);
  const h = (n: number | undefined) =>
    (n ?? 0).toString(16).toUpperCase().padStart(2, "0");
  return `0x${h(r)}${h(g)}${h(b)}${h(a)}`;
}

export function buildRustTokens(): string {
  const light = resolveSemanticColors("light", "blue");
  const dark = resolveSemanticColors("dark", "blue");
  const roles = Object.keys(light).sort();
  const out: string[] = [];

  out.push(`// GENERATED FILE - do not edit by hand.
// Producer: frontend/packages/ui/tokens/src/rust/build-rust.ts
// Regenerate: pnpm --filter @notrelix/ui-tokens generate:rust
#![allow(dead_code)]
`);

  out.push("/// Semantic colour roles as 0xRRGGBBAA, default accent.");
  out.push("#[derive(Clone, Copy, Debug)]\npub struct Colors {");
  for (const role of roles) out.push(`    pub ${snake(role)}: u32,`);
  out.push("}\n");
  for (const [name, colors] of [
    ["LIGHT", light],
    ["DARK", dark],
  ] as const) {
    out.push(`pub const ${name}: Colors = Colors {`);
    for (const role of roles)
      out.push(`    ${snake(role)}: ${hex8(colors[role]!)},`);
    out.push("};\n");
  }

  out.push(
    "/// One text role: size and line height in logical pixels, tracking in em.",
  );
  out.push(
    "#[derive(Clone, Copy, Debug)]\npub struct TextRole {\n    pub size: f32,\n    pub line_height: f32,\n    pub weight: u16,\n    pub tracking_em: f32,\n    pub mono: bool,\n}\n",
  );
  out.push("pub mod text {\n    use super::TextRole;");
  const scale: Record<string, number> = { ...fontSizeScale, ...fontSizeDense };
  for (const [role, spec] of Object.entries(textRoles)) {
    const size = scale[spec.size];
    if (size === undefined)
      throw new Error(`unknown font size step: ${spec.size}`);
    const tracking = parseFloat(spec.letterSpacing);
    out.push(
      `    pub const ${upper(role)}: TextRole = TextRole { size: ${f(px(size))}, line_height: ${f(px(spec.lineHeight))}, weight: ${spec.weight}, tracking_em: ${f(tracking)}, mono: ${spec.family === "mono"} };`,
    );
  }
  out.push("}\n");

  const lengths = (mod: string, entries: Record<string, string>) => {
    out.push(`pub mod ${mod} {`);
    for (const [k, v] of Object.entries(entries))
      out.push(
        `    pub const ${upper(k).replace(/^(\\d)/, "_$1")}: f32 = ${f(toPx(v))};`,
      );
    out.push("}\n");
  };
  lengths(
    "spacing",
    Object.fromEntries(Object.entries(spacing).map(([k, v]) => [`s${k}`, v])),
  );
  lengths("space", space);
  lengths("sizes", sizes);
  lengths("layout", layout);
  lengths("radius", {
    ...radius,
    ...Object.fromEntries(
      Object.entries(radiusRoles).map(([k, v]) => [`role-${k}`, v]),
    ),
  });

  out.push("pub mod motion {");
  for (const [k, ms] of Object.entries(durationMs))
    out.push(`    pub const ${upper(k)}_MS: u64 = ${ms};`);
  out.push("}");

  return `${out.join("\n")}\n`;
}

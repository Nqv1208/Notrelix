/**
 * @notrelix/features-auth - Rust emitter for the native desktop app.
 *
 * Produces `desktop/notrelix-desktop/src/catalog.rs` from the web `vi` auth catalog. The desktop never hand-copies a
 * string the catalog has: it lists the keys it uses here, and the Rust constants are generated from them. A key that
 * is not in the catalog stops the generation. Regenerate with `pnpm --filter @notrelix/features-auth generate:rust-copy`;
 * a unit test and the desktop CI job fail when the committed file drifts from this output.
 */
import { IDENTITY_ERROR, PROVIDER_ERROR_KIND } from "../core/utils/flow-error";
import { vi } from "../web/copy/auth.copy";
import { PROVIDER_ERROR_COPY } from "../web/copy/provider-error-copy";

export const RUST_COPY_PATH = "desktop/notrelix-desktop/src/catalog.rs";

/** The catalog keys (`<group>.<key>` under the `auth` namespace) the desktop sign-in screens use. */
const KEYS = [
  "email.label",
  "email.placeholder",
  "email.continue",
  "email.checking",
  "email.or",
  "email.google",
  "email.github",
  "email.noAccount",
  "email.createWorkspace",
  "email.invalid",
  "email.unreachable",
  "email.sessionEnded",
  "email.redirecting",
  "email.providerFailed",
  "password.title",
  "password.label",
  "password.wrong",
  "password.forgot",
  "password.signIn",
  "password.signingIn",
  "password.changeLabel",
  "password.lockTitle",
  "password.unreachable",
  "sso.title",
  "sso.lead",
  "sso.continue",
  "sso.redirecting",
  "sso.usePassword",
  "sso.refused",
  "sso.other",
  "sso.unreachable",
  "otp.title",
  "otp.lead",
  "otp.leadNoEmail",
  "otp.legend",
  "otp.verify",
  "otp.verifying",
  "otp.backup",
  "otp.backupLegend",
  "otp.backupHint",
  "otp.backupPlaceholder",
  "otp.useApp",
  "otp.back",
  "otp.wrong",
  "otp.expired",
  "otp.inactive",
  "otp.locked",
] as const;

/** The identity error codes the desktop screens tell apart (the web names them in `IDENTITY_ERROR`). */
const CODES = [
  "invalidCredentials",
  "tooManyAttempts",
  "invalidCode",
  "challengeInvalid",
  "accountInactive",
  "authSsoRequired",
  "ssoUnavailable",
] as const satisfies readonly (keyof typeof IDENTITY_ERROR)[];

const camelToScream = (v: string) =>
  v.replace(/([a-z0-9])([A-Z])/g, "$1_$2").toUpperCase();

function lookup(key: string): string {
  const [group, name] = key.split(".") as [string, string];
  const value = (vi as unknown as Record<string, Record<string, unknown>>)[
    group
  ]?.[name];
  if (typeof value !== "string")
    throw new Error(`auth.${key} is not a string in the vi catalog`);
  return value;
}

const constName = (key: string) => camelToScream(key.replace(".", "_"));
const str = (v: string) => JSON.stringify(v);

/** The key a provider sign-in's error code reads, the way the web sign-in page resolves it. */
function providerErrorKey(kind: string): string {
  if (kind === "mfa-required") return "email.mfaRequired";
  const name = (PROVIDER_ERROR_COPY as Record<string, string>)[kind];
  if (!name) throw new Error(`no copy for the provider error kind ${kind}`);
  return `email.${name}`;
}

export function buildRustCopy(): string {
  const providerKeys = Object.entries(PROVIDER_ERROR_KIND).map(
    ([code, kind]) => [code, providerErrorKey(kind)] as const,
  );
  const keys = [
    ...new Set<string>([...KEYS, ...providerKeys.map(([, key]) => key)]),
  ].sort();
  const out: string[] = [];
  out.push(`// GENERATED FILE - do not edit by hand.
// Producer: frontend/packages/features/auth/scripts/generate-rust-copy.ts
// Source: the \`vi\` auth catalog (frontend/packages/features/auth/src/web/copy/auth.copy.ts).
// Regenerate with: pnpm --filter @notrelix/features-auth generate:rust-copy
//
// \`{{name}}\` placeholders are filled at run time (see \`fill\` in copy.rs).
`);
  for (const key of keys)
    out.push(`pub const ${constName(key)}: &str = ${str(lookup(key))};`);
  out.push(`
/// Identity error codes the screens tell apart, as the web names them.
pub mod codes {`);
  for (const name of CODES)
    out.push(
      `    pub const ${camelToScream(name)}: &str = ${str(IDENTITY_ERROR[name])};`,
    );
  out.push(`}

/// What the sign-in page says for each code a provider or company sign-in ends with. \`None\` reads as a plain failure.
pub fn provider_error(code: &str) -> Option<&'static str> {
    Some(match code {`);
  for (const [code, key] of providerKeys)
    out.push(`        ${str(code)} => ${constName(key)},`);
  out.push(`        _ => return None,
    })
}
`);
  return out.join("\n");
}

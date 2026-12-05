/** Where the backend sends the browser back to the app (`returnUri` of the start). */
export const NATIVE_RETURN_URI = "notrelix://auth/callback";
/** A flow that is not finished by then is dropped (the backend drops it after the same time). */
export const NATIVE_FLOW_TTL_MS = 10 * 60 * 1000;

/** What PKCE needs from the platform: expo-crypto on the phone, node's crypto in the tests. */
export interface PkceCrypto {
  randomBytes(count: number): Uint8Array;
  /** SHA-256 of the text, as standard base64. */
  sha256Base64(text: string): Promise<string>;
}

const BASE64URL =
  "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_";

/** Base64 without padding, with `-` and `_` (RFC 4648 section 5). */
export function base64Url(bytes: Uint8Array): string {
  let out = "";
  for (let i = 0; i < bytes.length; i += 3) {
    const n =
      (bytes[i]! << 16) | ((bytes[i + 1] ?? 0) << 8) | (bytes[i + 2] ?? 0);
    out += BASE64URL[(n >> 18) & 63]! + BASE64URL[(n >> 12) & 63]!;
    if (i + 1 < bytes.length) out += BASE64URL[(n >> 6) & 63]!;
    if (i + 2 < bytes.length) out += BASE64URL[n & 63]!;
  }
  return out;
}

/** The S256 challenge of a verifier (RFC 7636 section 4.2). */
export async function challengeOf(
  verifier: string,
  crypto: PkceCrypto,
): Promise<string> {
  return (await crypto.sha256Base64(verifier))
    .replace(/\+/g, "-")
    .replace(/\//g, "_")
    .replace(/=+$/, "");
}

/** A fresh verifier (32 random bytes, 43 characters) and its challenge. Only the challenge ever leaves the phone. */
export async function createPkce(
  crypto: PkceCrypto,
): Promise<{ verifier: string; challenge: string }> {
  const verifier = base64Url(crypto.randomBytes(32));
  return { verifier, challenge: await challengeOf(verifier, crypto) };
}

export type NativeCallback =
  | { readonly kind: "code"; readonly code: string; readonly flow: string }
  | { readonly kind: "error"; readonly error: string; readonly flow: string };

/** Reads `notrelix://auth/callback?code=…&flow=…` or `?error=…&flow=…`; any other link is not a callback. */
export function parseCallback(url: string): NativeCallback | null {
  if (!url.startsWith(`${NATIVE_RETURN_URI}?`)) return null;
  const query = url.slice(NATIVE_RETURN_URI.length + 1).split("#")[0]!;
  const params = new URLSearchParams(query);
  const flow = params.get("flow");
  const code = params.get("code");
  const error = params.get("error");
  if (!flow || (code ? error : !error)) return null;
  return code
    ? { kind: "code", code, flow }
    : { kind: "error", error: error!, flow };
}

export interface NativeFlowTracker {
  /** Starts waiting for `flowId`; a newer start replaces the one before it. `expired` settles when the time runs out. */
  begin(flowId: string, verifier: string): { readonly expired: Promise<void> };
  /**
   * Takes the callback of the pending flow, once: the flow is gone afterwards. A link that is not a callback, one
   * that names another flow, or any link with no flow pending returns null and changes nothing.
   */
  accept(url: string): (NativeCallback & { readonly verifier: string }) | null;
  /** Drops the pending flow (the browser was closed, or the flow ended). */
  clear(): void;
}

export function createFlowTracker(
  options: {
    ttlMs?: number;
    /** Runs `run` after `ms` and returns what stops it; the tests drive it by hand. */
    schedule?: (run: () => void, ms: number) => () => void;
  } = {},
): NativeFlowTracker {
  const ttl = options.ttlMs ?? NATIVE_FLOW_TTL_MS;
  const schedule =
    options.schedule ??
    ((run, ms) => {
      const timer = setTimeout(run, ms);
      return () => clearTimeout(timer);
    });
  let pending: { flowId: string; verifier: string; stop: () => void } | null =
    null;
  const clear = () => {
    pending?.stop();
    pending = null;
  };
  return {
    begin(flowId, verifier) {
      clear();
      let settle!: () => void;
      const expired = new Promise<void>((resolve) => (settle = resolve));
      const entry = {
        flowId,
        verifier,
        stop: schedule(() => {
          if (pending === entry) pending = null;
          settle();
        }, ttl),
      };
      pending = entry;
      return { expired };
    },
    accept(url) {
      const callback = parseCallback(url);
      if (!pending || !callback || callback.flow !== pending.flowId)
        return null;
      const { verifier } = pending;
      clear();
      return { ...callback, verifier };
    },
    clear,
  };
}

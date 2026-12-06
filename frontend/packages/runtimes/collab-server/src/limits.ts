import * as decoding from "lib0/decoding";
import * as Y from "yjs";

export const LIMITS = {
  /** Live Update messages only; a reconnecting editor's step 2 may be larger. */
  maxLiveUpdateBytes: 256 * 1024,
  maxBadMessages: 3,
  /** Also the socket maxPayload. */
  maxDocBytes: 8 * 1024 * 1024,
  ratePerSecond: 50,
  burst: 200,
} as const;

const MSG_SYNC = 0;
const MSG_AWARENESS = 1;
const MSG_SYNC_REPLY = 4;
/** A message type Hocuspocus handles as a no-op when there is no reply channel. */
export const MSG_NOOP = 3;

export type Verdict =
  | { action: "allow" }
  | { action: "drop"; kind: "oversize" | "bad-update" | "viewer-awareness" }
  | {
      action: "close";
      code: number;
      reason: string;
      kind: "viewer-write" | "too-many-bad" | "rate" | "page-too-large";
    };

/** Token bucket: `rate` tokens per second, up to `burst`. */
class TokenBucket {
  private tokens: number;
  private last: number;
  constructor(
    private rate: number,
    private burst: number,
    private now: () => number,
  ) {
    this.tokens = burst;
    this.last = now();
  }
  take(): boolean {
    const t = this.now();
    this.tokens = Math.min(
      this.burst,
      this.tokens + ((t - this.last) / 1000) * this.rate,
    );
    this.last = t;
    if (this.tokens < 1) return false;
    this.tokens -= 1;
    return true;
  }
}

export interface MessageContext {
  readOnly: boolean;
  docBytes: () => number;
}

/** Position of the message type byte in a Hocuspocus message, or -1. */
export function messageTypeOffset(raw: Uint8Array): number {
  try {
    const d = decoding.createDecoder(raw);
    decoding.readVarString(d);
    return d.pos;
  } catch {
    return -1;
  }
}

/** Per connection: size, rate, viewer and bad-message policy for inbound messages. */
export class ConnectionGuard {
  private bad = 0;
  private bucket: TokenBucket;
  constructor(now: () => number = Date.now) {
    this.bucket = new TokenBucket(LIMITS.ratePerSecond, LIMITS.burst, now);
  }

  private reject(kind: "oversize" | "bad-update"): Verdict {
    this.bad += 1;
    if (this.bad >= LIMITS.maxBadMessages) {
      return {
        action: "close",
        code: 1008,
        reason: "too many bad messages",
        kind: "too-many-bad",
      };
    }
    return { action: "drop", kind };
  }

  check(raw: Uint8Array, ctx: MessageContext): Verdict {
    let type: number;
    let syncType = -1;
    let payload: Uint8Array = new Uint8Array(0);
    try {
      const d = decoding.createDecoder(raw);
      decoding.readVarString(d);
      type = decoding.readVarUint(d);
      if (type === MSG_SYNC || type === MSG_SYNC_REPLY) {
        syncType = decoding.readVarUint(d);
        payload = decoding.readVarUint8Array(d);
      }
    } catch {
      return this.reject("bad-update");
    }
    if (type === MSG_AWARENESS) {
      return ctx.readOnly
        ? { action: "drop", kind: "viewer-awareness" }
        : { action: "allow" };
    }
    if ((type !== MSG_SYNC && type !== MSG_SYNC_REPLY) || syncType < 1)
      return { action: "allow" };

    if (ctx.readOnly) {
      // An empty step 2 is the normal reply of every provider; anything else is a write.
      const empty = payload.length <= 2 && payload.every((b) => b === 0);
      return empty
        ? { action: "allow" }
        : {
            action: "close",
            code: 1008,
            reason: "read-only",
            kind: "viewer-write",
          };
    }
    if (!this.bucket.take()) {
      return {
        action: "close",
        code: 1008,
        reason: "rate limit",
        kind: "rate",
      };
    }
    if (syncType === 2) {
      if (payload.length > LIMITS.maxLiveUpdateBytes)
        return this.reject("oversize");
      try {
        Y.decodeUpdate(payload);
      } catch {
        return this.reject("bad-update");
      }
    }
    if (ctx.docBytes() + payload.length > LIMITS.maxDocBytes) {
      return {
        action: "close",
        code: 1009,
        reason: "page too large to edit live",
        kind: "page-too-large",
      };
    }
    return { action: "allow" };
  }
}

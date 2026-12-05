type CryptoLike = {
  randomUUID?: () => string;
  getRandomValues?: (bytes: Uint8Array) => Uint8Array;
};

function uuidV4(): string {
  const bytes = new Uint8Array(16);
  const crypto = (globalThis as { crypto?: CryptoLike }).crypto;
  if (crypto?.getRandomValues) crypto.getRandomValues(bytes);
  else
    for (let i = 0; i < 16; i += 1) bytes[i] = Math.floor(Math.random() * 256);
  bytes[6] = (bytes[6]! & 0x0f) | 0x40;
  bytes[8] = (bytes[8]! & 0x3f) | 0x80;
  const hex = Array.from(bytes, (b) => b.toString(16).padStart(2, "0"));
  return `${hex.slice(0, 4).join("")}-${hex.slice(4, 6).join("")}-${hex.slice(6, 8).join("")}-${hex.slice(8, 10).join("")}-${hex.slice(10).join("")}`;
}

/**
 * The Chat hooks make client message ids and idempotency keys with
 * `crypto.randomUUID`, which Hermes does not ship: this fills it in once.
 */
export function ensureRandomUuid(): void {
  const root = globalThis as { crypto?: CryptoLike };
  root.crypto ??= {};
  if (typeof root.crypto.randomUUID !== "function") {
    root.crypto.randomUUID = uuidV4;
  }
}

export { uuidV4 };

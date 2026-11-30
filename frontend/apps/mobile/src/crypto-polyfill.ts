export interface CryptoSource {
  randomUUID: () => string;
  getRandomValues: (array: never) => unknown;
}

/** Fills `target.crypto.randomUUID` and `getRandomValues` from `source` only where the engine has none (Hermes). */
export function installCryptoPolyfill(
  target: { crypto?: Partial<CryptoSource> },
  source: CryptoSource,
): void {
  const crypto = (target.crypto ??= {});
  crypto.randomUUID ??= source.randomUUID;
  crypto.getRandomValues ??= source.getRandomValues;
}

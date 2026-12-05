import { describe, expect, it } from "vitest";
import { installCryptoPolyfill, type CryptoSource } from "../crypto-polyfill";

const source: CryptoSource = {
  randomUUID: () => "from-expo",
  getRandomValues: (a) => a,
};

describe("installCryptoPolyfill", () => {
  it("installs both functions when the engine has no crypto", () => {
    const target: { crypto?: Partial<CryptoSource> } = {};
    installCryptoPolyfill(target, source);
    expect(target.crypto?.randomUUID?.()).toBe("from-expo");
    expect(target.crypto?.getRandomValues).toBe(source.getRandomValues);
  });

  it("fills only what is missing and leaves an existing implementation alone", () => {
    const own = () => "own";
    const target = { crypto: { randomUUID: own } as Partial<CryptoSource> };
    installCryptoPolyfill(target, source);
    expect(target.crypto.randomUUID).toBe(own);
    expect(target.crypto.getRandomValues).toBe(source.getRandomValues);
  });
});

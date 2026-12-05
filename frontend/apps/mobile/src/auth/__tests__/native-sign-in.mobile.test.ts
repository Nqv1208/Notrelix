import { createHash, randomBytes } from "node:crypto";
import { describe, expect, it } from "vitest";
import {
  NATIVE_FLOW_TTL_MS,
  base64Url,
  challengeOf,
  createFlowTracker,
  createPkce,
  parseCallback,
  type PkceCrypto,
} from "../native-sign-in";

/** node's crypto standing in for expo-crypto. */
const nodeCrypto: PkceCrypto = {
  randomBytes: (count) => new Uint8Array(randomBytes(count)),
  sha256Base64: async (text) =>
    createHash("sha256").update(text).digest("base64"),
};

/** A timer the test fires by hand. */
function manualTimer() {
  const jobs = new Map<number, { run: () => void; ms: number }>();
  let next = 0;
  return {
    schedule: (run: () => void, ms: number) => {
      const id = next++;
      jobs.set(id, { run, ms });
      return () => void jobs.delete(id);
    },
    fire: () => [...jobs.values()].forEach((job) => job.run()),
    delays: () => [...jobs.values()].map((job) => job.ms),
    pending: () => jobs.size,
  };
}

const callback = (query: string) => `notrelix://auth/callback?${query}`;

describe("PKCE", () => {
  it("the S256 challenge of the RFC 7636 example verifier is the RFC's", async () => {
    expect(
      await challengeOf(
        "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk",
        nodeCrypto,
      ),
    ).toBe("E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM");
  });

  it("makes a 43-character base64url verifier from 32 random bytes, and a different one each time", async () => {
    const a = await createPkce(nodeCrypto);
    const b = await createPkce(nodeCrypto);
    expect(a.verifier).toMatch(/^[A-Za-z0-9_-]{43}$/);
    expect(a.verifier).not.toBe(b.verifier);
    expect(a.challenge).toBe(
      createHash("sha256").update(a.verifier).digest("base64url"),
    );
    expect(a.challenge).not.toContain(a.verifier);
  });

  it("encodes base64url without padding, + or /", () => {
    expect(base64Url(new Uint8Array([251, 255, 254]))).toBe("-__-");
    expect(base64Url(new Uint8Array([1]))).toBe("AQ");
    expect(base64Url(new Uint8Array([1, 2]))).toBe("AQI");
    expect(base64Url(new Uint8Array(0))).toBe("");
  });
});

describe("callback parsing", () => {
  it("reads a code with its flow", () => {
    expect(parseCallback(callback("code=abc&flow=f1"))).toEqual({
      kind: "code",
      code: "abc",
      flow: "f1",
    });
  });

  it("reads an error with its flow", () => {
    expect(
      parseCallback(callback("error=identity.native.cancelled&flow=f1")),
    ).toEqual({
      kind: "error",
      error: "identity.native.cancelled",
      flow: "f1",
    });
  });

  it.each([
    ["another scheme", "https://app.notrelix.me/auth/callback?code=a&flow=f1"],
    ["another path", "notrelix://auth/other?code=a&flow=f1"],
    ["the bare path", "notrelix://auth/callback"],
    ["no flow", callback("code=abc")],
    ["no code and no error", callback("flow=f1")],
    ["a code and an error together", callback("code=a&error=x&flow=f1")],
    ["an empty code", callback("code=&flow=f1")],
    ["not a link", "garbage"],
  ])("ignores %s", (_name, url) => {
    expect(parseCallback(url)).toBeNull();
  });
});

describe("pending flow", () => {
  it("hands the callback of the pending flow over with its verifier", () => {
    const tracker = createFlowTracker({ schedule: manualTimer().schedule });
    tracker.begin("f1", "verifier-1");
    expect(tracker.accept(callback("code=abc&flow=f1"))).toEqual({
      kind: "code",
      code: "abc",
      flow: "f1",
      verifier: "verifier-1",
    });
  });

  it("requires the flow id to match, and keeps waiting after a link for another flow", () => {
    const tracker = createFlowTracker({ schedule: manualTimer().schedule });
    tracker.begin("f1", "verifier-1");
    expect(tracker.accept(callback("code=evil&flow=f2"))).toBeNull();
    expect(tracker.accept(callback("code=evil"))).toBeNull();
    expect(tracker.accept("https://example.com/?code=evil&flow=f1")).toBeNull();
    expect(tracker.accept(callback("code=abc&flow=f1"))).toMatchObject({
      code: "abc",
    });
  });

  it("accepts a callback only once", () => {
    const tracker = createFlowTracker({ schedule: manualTimer().schedule });
    tracker.begin("f1", "verifier-1");
    expect(tracker.accept(callback("code=abc&flow=f1"))).not.toBeNull();
    expect(tracker.accept(callback("code=abc&flow=f1"))).toBeNull();
    expect(tracker.accept(callback("error=x&flow=f1"))).toBeNull();
  });

  it("an error callback also uses the flow up", () => {
    const tracker = createFlowTracker({ schedule: manualTimer().schedule });
    tracker.begin("f1", "verifier-1");
    expect(
      tracker.accept(callback("error=identity.oauth.denied&flow=f1")),
    ).toMatchObject({
      kind: "error",
    });
    expect(tracker.accept(callback("code=abc&flow=f1"))).toBeNull();
  });

  it("does nothing for a callback when no flow is pending", () => {
    const tracker = createFlowTracker({ schedule: manualTimer().schedule });
    expect(tracker.accept(callback("code=abc&flow=f1"))).toBeNull();
    tracker.begin("f1", "verifier-1");
    tracker.clear();
    expect(tracker.accept(callback("code=abc&flow=f1"))).toBeNull();
  });

  it("a newer flow replaces the older one", () => {
    const tracker = createFlowTracker({ schedule: manualTimer().schedule });
    tracker.begin("f1", "verifier-1");
    tracker.begin("f2", "verifier-2");
    expect(tracker.accept(callback("code=a&flow=f1"))).toBeNull();
    expect(tracker.accept(callback("code=b&flow=f2"))).toMatchObject({
      verifier: "verifier-2",
    });
  });

  it("times out after ten minutes: the flow is gone and `expired` settles", async () => {
    const timer = manualTimer();
    const tracker = createFlowTracker({ schedule: timer.schedule });
    const { expired } = tracker.begin("f1", "verifier-1");
    expect(timer.delays()).toEqual([NATIVE_FLOW_TTL_MS]);
    expect(NATIVE_FLOW_TTL_MS).toBe(10 * 60 * 1000);
    timer.fire();
    await expect(expired).resolves.toBeUndefined();
    expect(tracker.accept(callback("code=abc&flow=f1"))).toBeNull();
  });

  it("a finished flow stops its timer", () => {
    const timer = manualTimer();
    const tracker = createFlowTracker({ schedule: timer.schedule });
    tracker.begin("f1", "verifier-1");
    tracker.accept(callback("code=abc&flow=f1"));
    expect(timer.pending()).toBe(0);
  });
});

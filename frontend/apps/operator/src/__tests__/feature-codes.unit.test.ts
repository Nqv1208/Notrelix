import { readFileSync } from "node:fs";
import { describe, expect, it } from "vitest";
import { FEATURE_CODES } from "../api";

const CODES_SOURCE =
  "../../../../../backend/src/Notrelix.Application/Features/Billing/Public/Facts/IBillingCapabilityFacts.cs";

describe("FEATURE_CODES", () => {
  it("offers every capability the backend defines, so a plan or an override can carry each one", () => {
    const source = readFileSync(new URL(CODES_SOURCE, import.meta.url), "utf8");
    const defined = [
      ...source.matchAll(/public const string \w+ = "([A-Z_]+)";/g),
    ].map((match) => match[1]);

    expect(defined.length).toBeGreaterThan(0);
    expect([...FEATURE_CODES].sort()).toEqual(defined.sort());
  });
});

import { describe, expect, it } from "vitest";
import { readFileSync } from "node:fs";
import { join, resolve } from "node:path";
import { checkUiActions } from "../check-ui-actions";

const fixturesRoot = resolve(__dirname, "fixtures/ui-actions");

describe("checkUiActions", () => {
  it("accepts callbacks, disabled, submit, asChild and compound trigger children (TST-042, TST-043)", () => {
    const result = checkUiActions(join(fixturesRoot, "valid"));

    expect(result.ok).toBe(true);
    expect(result.violations).toEqual([]);
  });

  it("rejects an enabled native button with no semantics (TST-040)", () => {
    const result = checkUiActions(join(fixturesRoot, "dead-native"));

    expect(result.ok).toBe(false);
    expect(result.violations).toHaveLength(1);
    expect(result.violations[0]).toEqual(
      expect.objectContaining({
        code: "DEAD_ENABLED_CONTROL",
        message: expect.stringContaining("<button>"),
      }),
    );
    expect(result.violations[0]?.message).toMatch(/actions\.tsx:\d+ <button>/);
  });

  it("rejects an enabled imported Button with no semantics (TST-041)", () => {
    const result = checkUiActions(join(fixturesRoot, "dead-imported"));

    expect(result.ok).toBe(false);
    expect(result.violations).toHaveLength(1);
    expect(result.violations[0]).toEqual(
      expect.objectContaining({
        code: "DEAD_ENABLED_CONTROL",
        message: expect.stringContaining("<Button>"),
      }),
    );
  });

  it("accepts a button that gets its action from the trigger or close element it ends up in", () => {
    const result = checkUiActions(join(fixturesRoot, "valid-composed"));

    expect(result.checkedSources).toBe(2);
    expect(result.violations).toEqual([]);
  });

  it("still rejects a composed button that nothing gives an action", () => {
    const result = checkUiActions(join(fixturesRoot, "dead-composed"));
    const source = readFileSync(
      join(
        fixturesRoot,
        "dead-composed/packages/product/work-management/web/src/actions.tsx",
      ),
      "utf8",
    ).split("\n");
    const flagged = result.violations.map((violation) => {
      const line = Number(/actions\.tsx:(\d+) /.exec(violation.message)?.[1]);
      return /dead: [^"<]+/.exec(source[line - 1] ?? "")?.[0];
    });

    expect(flagged).toEqual([
      "dead: also rendered loose",
      "dead: no asChild",
      "dead: self-closing",
      "dead: wrapper without a callback",
      "dead: prop in a div",
      "dead: spreads its own object",
    ]);
  });

  it("reports missing registered sources and invalid manifests", () => {
    const missingRoot = join(fixturesRoot, "valid");
    const result = checkUiActions(missingRoot);

    expect(result.checkedSources).toBe(1);
  });
});

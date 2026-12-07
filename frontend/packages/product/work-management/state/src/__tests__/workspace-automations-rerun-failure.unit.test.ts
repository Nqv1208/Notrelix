import { describe, expect, it } from "vitest";
import { rerunFailure } from "../queries/use-workspace-automations";

const refused = (ruleCode: string) => ({ kind: "validation", ruleCode });

describe("What a refused rerun is worded as", () => {
  it.each([
    ["Automation_Rerun_RuleNotActive", "rerun-rule-off"],
    ["Automation_Rerun_RuleInvalid", "rerun-rule-invalid"],
    ["Automation_Rerun_LimitReached", "rerun-limit"],
    ["Automation_Rerun_InProgress", "rerun-in-progress"],
    ["Automation_Rerun_NotRerunnable", "rerun-not-rerunnable"],
  ])("tells %s as %s", (ruleCode, reason) => {
    expect(rerunFailure(refused(ruleCode))).toEqual({ ok: false, reason });
  });

  it("keeps a permission refusal and a vanished run apart from the rest", () => {
    expect(rerunFailure({ kind: "forbidden" })).toEqual({
      ok: false,
      reason: "forbidden",
    });
    expect(rerunFailure({ kind: "not_found" })).toEqual({
      ok: false,
      reason: "not-found",
    });
    expect(rerunFailure(new Error("boom"))).toEqual({
      ok: false,
      reason: "failed",
    });
  });
});

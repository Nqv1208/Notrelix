import { describe, expect, it } from "vitest";
import { manualRunFailure } from "../queries/use-manual-automations";

describe("A refused press on Run", () => {
  it.each([
    [{ ruleCode: "Automation_Manual_RuleNotActive" }, "rule-off"],
    [{ ruleCode: "Automation_Manual_NotManual" }, "not-manual"],
    [{ ruleCode: "Automation_Manual_NotStarted" }, "not-started"],
    [{ kind: "forbidden" }, "forbidden"],
    [{ kind: "not_found" }, "not-found"],
    [new Error("offline"), "failed"],
  ])("is told by the server's code first: %j", (error, reason) => {
    expect(manualRunFailure(error)).toEqual({ ok: false, reason });
  });
});

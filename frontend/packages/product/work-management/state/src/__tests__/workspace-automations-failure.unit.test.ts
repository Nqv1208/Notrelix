import { describe, expect, it } from "vitest";
import { automationWriteFailure } from "../queries/use-workspace-automations";

const refused = (extra: Record<string, unknown>) => ({
  kind: "validation",
  message: "Refused.",
  ...extra,
});

describe("What a refused rule write is worded as", () => {
  it("names the plan limit by Billing's stable code, whatever the status", () => {
    expect(
      automationWriteFailure({
        kind: "forbidden",
        ruleCode: "Billing_Usage_FeatureLimitExceeded",
      }),
    ).toEqual({ ok: false, reason: "limit" });
    expect(
      automationWriteFailure(
        refused({ ruleCode: "Billing_Usage_FeatureLimitExceeded" }),
      ),
    ).toEqual({ ok: false, reason: "limit" });
  });

  it.each([
    ["Automation_Rule_NameCannotBeEmpty", "name"],
    ["Automation_Rule_MustHaveTrigger", "trigger"],
    ["Automation_Rule_MustHaveAction", "actions"],
    ["Automation_Action_InvalidType", "actions"],
    ["Automation_Trigger_NotRunnable", "trigger-unavailable"],
    ["Automation_Action_NotRunnable", "action-unavailable"],
    ["Automation_Configuration_SecretFieldNotAllowed", "secret"],
    ["Automation_Action_SlackConnectionNotFound", "slack-not-found"],
    ["Automation_Action_SlackConnectionNotActive", "slack-not-active"],
    ["Automation_Action_SlackConnectionExpired", "slack-expired"],
    ["Automation_Action_SlackConnectionNotGranted", "slack-not-granted"],
    ["Automation_ActionValidator_InvalidSlackMessageJson", "slack-message"],
  ])("ties %s to the %s of the form", (ruleCode, invalidArea) => {
    expect(automationWriteFailure(refused({ ruleCode }))).toEqual({
      ok: false,
      reason: "invalid",
      invalidArea,
    });
  });

  it("ties a rejected property of the request to its part of the form", () => {
    expect(
      automationWriteFailure(refused({ validationErrors: { Name: ["x"] } })),
    ).toMatchObject({ invalidArea: "name" });
    expect(
      automationWriteFailure(
        refused({ validationErrors: { "Actions[0].Configuration": ["x"] } }),
      ),
    ).toMatchObject({ invalidArea: "actions" });
  });

  it("leaves a rejection it cannot place as a plain invalid notice", () => {
    expect(automationWriteFailure(refused({}))).toEqual({
      ok: false,
      reason: "invalid",
    });
  });

  it("keeps the other refusals as they were", () => {
    expect(automationWriteFailure({ kind: "conflict" })).toEqual({
      ok: false,
      reason: "conflict",
    });
    expect(
      automationWriteFailure(
        refused({ ruleCode: "Automation_Rule_TooManyRules" }),
      ),
    ).toEqual({ ok: false, reason: "too-many" });
    expect(automationWriteFailure({ kind: "server" })).toEqual({
      ok: false,
      reason: "failed",
    });
  });
});

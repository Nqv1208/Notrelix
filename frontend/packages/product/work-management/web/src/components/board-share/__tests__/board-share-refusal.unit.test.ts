import { describe, expect, it } from "vitest";
import { en, vi } from "../board-share.copy";
import { grantRefusalMessage } from "../board-share-refusal";

describe("grantRefusalMessage (UC-GOV-D06)", () => {
  it.each([
    [{ kind: "forbidden", ruleCode: null }, "forbidden"],
    [{ kind: "not-found", ruleCode: null }, "gone"],
    [{ kind: "network", ruleCode: null }, "network"],
    [{ kind: "validation", ruleCode: null }, "invalid"],
    [
      { kind: "rule", ruleCode: "PermissionSubjectMustBelongToWorkspace" },
      "notInWorkspace",
    ],
    [
      {
        kind: "rule",
        ruleCode: "Governance_ResourcePermission_ViewerRoleCapsGrant",
      },
      "viewerCap",
    ],
  ] as const)("names the refusal %j in both languages", (failure, key) => {
    expect(grantRefusalMessage(failure, en)).toBe(en.refusal[key]);
    expect(grantRefusalMessage(failure, vi)).toBe(vi.refusal[key]);
    expect(vi.refusal[key]).not.toBe(en.refusal[key]);
  });

  it("leaves an unknown rule and a conflict to the producer's own message", () => {
    expect(
      grantRefusalMessage({ kind: "rule", ruleCode: "Other" }, en),
    ).toBeNull();
    expect(
      grantRefusalMessage({ kind: "conflict", ruleCode: null }, en),
    ).toBeNull();
    expect(
      grantRefusalMessage({ kind: "unknown", ruleCode: null }, en),
    ).toBeNull();
  });
});

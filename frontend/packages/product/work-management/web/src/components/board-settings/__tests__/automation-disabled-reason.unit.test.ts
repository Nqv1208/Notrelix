import { describe, expect, it } from "vitest";
import { disabledReasonText } from "../automation-disabled-reason";
import { workspaceRulesEn } from "../workspace-rules.copy";

describe("disabledReasonText", () => {
  it("words a board archive in the person's language, not the backend sentence", () => {
    const text = disabledReasonText(
      workspaceRulesEn,
      "The rule's board was archived.",
    );

    expect(text).toBe(workspaceRulesEn.disabledReasons.boardArchived);
    expect(text).not.toBe("The rule's board was archived.");
  });

  it("keeps an unknown reason as the backend sent it", () => {
    expect(disabledReasonText(workspaceRulesEn, "Some other stop.")).toBe(
      "Some other stop.",
    );
  });
});

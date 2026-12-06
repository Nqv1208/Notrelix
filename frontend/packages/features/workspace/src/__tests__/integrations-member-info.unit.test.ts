import { describe, expect, it } from "vitest";
import { memberInfoText } from "../web/integrations/integrations-models";
import { durationText } from "../web/reports/work-report-surface";

const copy = {
  memberInfo: "Ask {{names}}.",
  memberInfoNoAdmin: "Ask a workspace admin.",
};

describe("memberInfoText", () => {
  it("asks a workspace admin when the list is empty or only blanks, never leaving a hole", () => {
    expect(memberInfoText(copy, [])).toBe("Ask a workspace admin.");
    expect(memberInfoText(copy, ["", "  "], "vi")).toBe(
      "Ask a workspace admin.",
    );
  });

  it("names one admin, and joins two or three with the language's own 'or'", () => {
    expect(memberInfoText(copy, ["Lan"])).toBe("Ask Lan.");
    expect(memberInfoText(copy, ["Lan", "Minh"], "en")).toBe(
      "Ask Lan or Minh.",
    );
    expect(memberInfoText(copy, ["Lan", "Minh", "Tuan"], "en")).toBe(
      "Ask Lan, Minh, or Tuan.",
    );
    expect(memberInfoText(copy, ["Lan", "Minh"], "vi")).toBe(
      "Ask Lan hoặc Minh.",
    );
  });
});

describe("durationText", () => {
  const units = {
    minutes: "{{count}} min",
    hour: "{{count}} hour",
    hours: "{{count}} hours",
    day: "{{count}} day",
    days: "{{count}} days",
  };

  it("shows minutes below an hour, and singular for exactly one", () => {
    expect(durationText(units, 360)).toBe("6 min");
    expect(durationText(units, 20)).toBe("1 min");
    expect(durationText(units, 3_600)).toBe("1 hour");
    expect(durationText(units, 5_400)).toBe("1.5 hours");
    expect(durationText(units, 86_400)).toBe("1 day");
    expect(durationText(units, 3 * 86_400)).toBe("3 days");
  });
});

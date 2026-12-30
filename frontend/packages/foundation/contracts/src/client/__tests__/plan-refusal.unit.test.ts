import { describe, expect, it } from "vitest";
import { planRefusalOf } from "../plan-refusal";

describe("Why the plan refused a request", () => {
  it.each(["not_included", "limit_reached", "on_hold", "unavailable"] as const)(
    "reads %s from the problem, whatever the status",
    (planReason) => {
      expect(planRefusalOf({ status: 400, details: { planReason } })).toBe(
        planReason,
      );
      expect(
        planRefusalOf(
          Object.assign(new Error("x"), {
            status: 403,
            details: { errorCode: "plan.feature_not_enabled", planReason },
          }),
        ),
      ).toBe(planReason);
    },
  );

  it("answers null when the refusal is not about the plan, so no upgrade is offered for a missing permission", () => {
    expect(
      planRefusalOf({ status: 403, details: { errorCode: "auth.forbidden" } }),
    ).toBeNull();
    expect(
      planRefusalOf({ details: { planReason: "something_new" } }),
    ).toBeNull();
    expect(planRefusalOf({ details: { planReason: 4 } })).toBeNull();
    expect(planRefusalOf({ details: "text" })).toBeNull();
    expect(planRefusalOf(new Error("offline"))).toBeNull();
    expect(planRefusalOf(null)).toBeNull();
    expect(planRefusalOf(undefined)).toBeNull();
  });
});

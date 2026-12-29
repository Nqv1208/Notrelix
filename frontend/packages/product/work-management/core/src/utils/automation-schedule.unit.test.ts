import { describe, expect, it } from "vitest";
import type { AutomationScheduleInput } from "../types/workspace-automation-types";
import {
  defaultSchedule,
  isScheduleReady,
  nextScheduleRun,
} from "./automation-schedule";

const at = (iso: string) => new Date(iso);
const schedule = (
  overrides: Partial<AutomationScheduleInput>,
): AutomationScheduleInput => ({
  ...defaultSchedule("UTC"),
  ...overrides,
});

// The cases mirror the server's `ScheduleOccurrencesTests`, so the editor's preview and the scheduler agree.
describe("nextScheduleRun", () => {
  it("shows the next 09:00 of a daily Hanoi schedule (09:00 Hanoi is 02:00 UTC)", () => {
    const daily = schedule({ timeZone: "Asia/Ho_Chi_Minh" });
    expect(nextScheduleRun(daily, at("2026-10-11T01:00:00Z"))).toEqual(
      at("2026-10-11T02:00:00Z"),
    );
  });

  it("moves to the next day when asked at the occurrence itself", () => {
    const daily = schedule({ timeZone: "Asia/Ho_Chi_Minh" });
    expect(nextScheduleRun(daily, at("2026-10-11T02:00:00Z"))).toEqual(
      at("2026-10-12T02:00:00Z"),
    );
  });

  it("rolls a weekly schedule over the week boundary and skips days that are not chosen", () => {
    const weekly = schedule({ repeat: "weekly", days: [1, 3, 5] });
    expect(nextScheduleRun(weekly, at("2026-10-11T12:00:00Z"))).toEqual(
      at("2026-10-12T09:00:00Z"),
    );
    expect(nextScheduleRun(weekly, at("2026-10-12T09:00:00Z"))).toEqual(
      at("2026-10-14T09:00:00Z"),
    );
    expect(
      nextScheduleRun(
        schedule({ repeat: "weekly", days: [7], time: "08:00" }),
        at("2026-10-12T09:00:00Z"),
      ),
    ).toEqual(at("2026-10-18T08:00:00Z"));
  });

  it("keeps the local time across the start of daylight saving", () => {
    const newYork = schedule({ timeZone: "America/New_York" });
    expect(nextScheduleRun(newYork, at("2026-03-07T14:00:00Z"))).toEqual(
      at("2026-03-08T13:00:00Z"),
    );
  });

  it("reads a time in the spring gap at the offset before the gap, and a repeated hour at its first occurrence", () => {
    const gap = schedule({ timeZone: "America/New_York", time: "02:30" });
    expect(nextScheduleRun(gap, at("2026-03-08T00:00:00Z"))).toEqual(
      at("2026-03-08T07:30:00Z"),
    );
    const overlap = schedule({ timeZone: "America/New_York", time: "01:30" });
    const first = nextScheduleRun(overlap, at("2026-10-31T12:00:00Z"));
    expect(first).toEqual(at("2026-11-01T05:30:00Z"));
    expect(nextScheduleRun(overlap, first!)!.getTime()).toBeGreaterThan(
      first!.getTime() + 12 * 3_600_000,
    );
  });

  it("gives no run for a schedule the server would refuse", () => {
    expect(nextScheduleRun(schedule({ time: "9:00" }), new Date())).toBeNull();
    expect(
      nextScheduleRun(schedule({ timeZone: "Nowhere/Land" }), new Date()),
    ).toBeNull();
    expect(
      nextScheduleRun(schedule({ repeat: "weekly", days: [] }), new Date()),
    ).toBeNull();
  });
});

describe("isScheduleReady", () => {
  it("needs a clock time, a known zone and, when weekly, a day", () => {
    expect(isScheduleReady(schedule({}))).toBe(true);
    expect(isScheduleReady(schedule({ time: "24:00" }))).toBe(false);
    expect(isScheduleReady(schedule({ repeat: "weekly", days: [2] }))).toBe(
      true,
    );
    expect(isScheduleReady(schedule({ repeat: "weekly" }))).toBe(false);
  });
});

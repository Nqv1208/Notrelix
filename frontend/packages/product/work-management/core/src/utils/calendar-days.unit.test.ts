import { describe, expect, it } from "vitest";
import {
  dueOnDay,
  fieldWireValue,
  findDueField,
  momentOnDay,
  spanOnDays,
  startOnDay,
  writtenDay,
  zonedInstant,
} from "./calendar-days";
import { dayOf } from "../filters/compound-filter";

const date = (id: string, isSystemField = false) => ({
  id,
  fieldType: "date" as const,
  isSystemField,
});

describe("the day of a Date field", () => {
  it.each([
    ["2026-06-10T00:00:00.000Z", "2026-06-10"],
    ["2026-06-10T18:30:00Z", "2026-06-10"],
    ["2026-06-11T01:30:00+07:00", "2026-06-11"],
    ["2026-06-10", "2026-06-10"],
  ])("reads %s as the day it was written with", (stored, day) => {
    expect(writtenDay(stored)).toBe(day);
  });

  it("is nothing for an empty or unreadable value", () => {
    for (const value of [undefined, null, "", "soon", 20260610])
      expect(writtenDay(value)).toBeNull();
  });

  it("is sent in the form the server stores; other values are sent as they are", () => {
    expect(fieldWireValue(date("d"), "2026-06-10")).toBe(
      "2026-06-10T00:00:00.000Z",
    );
    expect(fieldWireValue(date("d"), null)).toBeNull();
    expect(fieldWireValue({ fieldType: "text" }, "2026-06-10")).toBe(
      "2026-06-10",
    );
  });
});

describe("the field that stands for the due", () => {
  it("is the board's own Due field, also when another Date field comes first", () => {
    expect(findDueField([date("signed"), date("due", true)])?.id).toBe("due");
  });

  it("is the first Date field of a board without its own Due field", () => {
    expect(findDueField([date("signed"), date("paid")])?.id).toBe("signed");
    expect(findDueField([])).toBeUndefined();
  });
});

describe.each([
  // 17:00 of 10 June: 21:00 UTC in New York, 03:00 UTC in Kiritimati (UTC+14), 10:00 UTC in Hanoi.
  ["America/New_York", "2026-06-10T21:00:00.000Z", "2026-06-10T12:00:00.000Z"],
  [
    "Pacific/Kiritimati",
    "2026-06-10T03:00:00.000Z",
    "2026-06-09T18:00:00.000Z",
  ],
  ["Asia/Ho_Chi_Minh", "2026-06-10T10:00:00.000Z", "2026-06-10T01:00:00.000Z"],
])("a start or due picked as a day in %s", (timeZone, due, start) => {
  it("is a moment of that day there", () => {
    expect(dueOnDay("2026-06-10", timeZone)).toBe(due);
    expect(startOnDay("2026-06-10", timeZone)).toBe(start);
    expect(dayOf(due, timeZone)).toBe("2026-06-10");
    expect(dayOf(start, timeZone)).toBe("2026-06-10");
  });

  it("keeps the stored time when the day did not change, takes the picked day otherwise, and clears", () => {
    const stored = zonedInstant("2026-06-10", 21, 15, timeZone);
    expect(momentOnDay("2026-06-10", stored, dueOnDay, timeZone)).toBe(stored);
    expect(momentOnDay("2026-06-11", stored, dueOnDay, timeZone)).toBe(
      dueOnDay("2026-06-11", timeZone),
    );
    expect(momentOnDay(null, stored, dueOnDay, timeZone)).toBeNull();
    expect(momentOnDay("2026-06-10", null, dueOnDay, timeZone)).toBe(due);
  });
});

it("a start picked on the day of a due stored earlier that day keeps the two in order", () => {
  // A due stored as midnight UTC is 07:00 in Hanoi, before the 08:00 of a start picked for the same day.
  const day = "2026-06-10";
  const zone = "Asia/Ho_Chi_Minh";
  expect(
    spanOnDays({ start: day, due: day }, { due: `${day}T00:00:00.000Z` }, zone),
  ).toEqual({ startDate: startOnDay(day, zone), dueDate: dueOnDay(day, zone) });
  // In order already: the stored time stays.
  expect(
    spanOnDays({ start: day, due: day }, { due: `${day}T09:30:00Z` }, zone),
  ).toEqual({
    startDate: startOnDay(day, zone),
    dueDate: `${day}T09:30:00Z`,
  });
});

it("a day on which the clock changes keeps its own 17:00", () => {
  // New York leaves daylight saving time on 1 November 2026.
  expect(dueOnDay("2026-10-31", "America/New_York")).toBe(
    "2026-10-31T21:00:00.000Z",
  );
  expect(dueOnDay("2026-11-01", "America/New_York")).toBe(
    "2026-11-01T22:00:00.000Z",
  );
});

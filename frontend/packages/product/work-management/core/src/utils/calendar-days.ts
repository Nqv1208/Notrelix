import { dayOf } from "../filters/compound-filter";
import type { FieldDefinition } from "../types/field-types";

const DAY = /^\d{4}-\d{2}-\d{2}/;
const PLAIN_DAY = /^\d{4}-\d{2}-\d{2}$/;

/**
 * The board's own Due field shows the item's due date, which is a moment: its
 * day is the day in the workspace's time zone. Every other Date field holds a
 * day, see `writtenDay`.
 */
export const showsItemDue = (
  field: Pick<FieldDefinition, "fieldType" | "isSystemField">,
): boolean => field.fieldType === "date" && field.isSystemField;

/**
 * The field that stands for the item's due date: the board's own Due field, or
 * the first Date field of a board without one.
 */
export const findDueField = <
  T extends Pick<FieldDefinition, "fieldType" | "isSystemField">,
>(
  fields: readonly T[],
): T | undefined =>
  fields.find(showsItemDue) ??
  fields.find((field) => field.fieldType === "date");

/** The day a Date field holds, as it was written: the same day in every time zone (never a moment to convert). */
export function writtenDay(value: unknown): string | null {
  return typeof value === "string" && DAY.test(value)
    ? value.slice(0, 10)
    : null;
}

/** The value a write sends for a field: a picked day in the form the server stores, any other value as it is. */
export function fieldWireValue(
  field: Pick<FieldDefinition, "fieldType"> | undefined,
  value: unknown,
): unknown {
  return field?.fieldType === "date" &&
    typeof value === "string" &&
    PLAIN_DAY.test(value)
    ? `${value}T00:00:00.000Z`
    : value;
}

export interface CalendarParts {
  readonly year: number;
  readonly month: number;
  readonly day: number;
  readonly hour: number;
  readonly minute: number;
}

/** Wall-clock parts of `date` in `timeZone` (the runtime zone when omitted). */
export function calendarParts(date: Date, timeZone?: string): CalendarParts {
  const parts = new Intl.DateTimeFormat("en-GB", {
    timeZone,
    year: "numeric",
    month: "2-digit",
    day: "2-digit",
    hour: "2-digit",
    minute: "2-digit",
    hourCycle: "h23",
  }).formatToParts(date);
  const value = (type: Intl.DateTimeFormatPartTypes) =>
    Number(parts.find((part) => part.type === type)?.value ?? 0);
  return {
    year: value("year"),
    month: value("month"),
    day: value("day"),
    hour: value("hour"),
    minute: value("minute"),
  };
}

/**
 * The instant of `hour`:`minute` on `day` ("YYYY-MM-DD") in `timeZone` (the
 * runtime zone when omitted), as an ISO date-time. The zone's offset is read
 * at that moment, so it holds for zones with a daylight-saving change too.
 */
export function zonedInstant(
  day: string,
  hour: number,
  minute: number,
  timeZone?: string,
): string {
  const [year = 1970, month = 1, date = 1] = day.split("-").map(Number);
  const wall = Date.UTC(year, month - 1, date, hour, minute);
  let instant = wall;
  // Two passes settle the offset around a daylight-saving change.
  for (let pass = 0; pass < 2; pass += 1) {
    const parts = calendarParts(new Date(instant), timeZone);
    const shown = Date.UTC(
      parts.year,
      parts.month - 1,
      parts.day,
      parts.hour,
      parts.minute,
    );
    instant += wall - shown;
  }
  return new Date(instant).toISOString();
}

/** A start picked as a day only begins at 08:00 of that day in the workspace's time zone. */
export const startOnDay = (day: string, timeZone?: string): string =>
  zonedInstant(day, 8, 0, timeZone);

/** A due picked as a day only ends at 17:00 of that day in the workspace's time zone. */
export const dueOnDay = (day: string, timeZone?: string): string =>
  zonedInstant(day, 17, 0, timeZone);

/**
 * The start or due a day picker writes: the stored moment when its day did not
 * change (its time stays), else the hour `onDay` gives the picked day; `null`
 * clears it.
 */
export function momentOnDay(
  day: string | null,
  stored: string | null | undefined,
  onDay: (day: string, timeZone?: string) => string,
  timeZone?: string,
): string | null {
  if (!day) return null;
  return stored && dayOf(stored, timeZone) === day
    ? stored
    : onDay(day, timeZone);
}

/**
 * The start and due that a pair of day pickers writes. A stored time can put
 * the due before the start of the same day; both then take their usual hours.
 */
export function spanOnDays(
  days: { readonly start: string | null; readonly due: string | null },
  stored: { readonly start?: string | null; readonly due?: string | null },
  timeZone?: string,
): { startDate: string | null; dueDate: string | null } {
  const startDate = momentOnDay(days.start, stored.start, startOnDay, timeZone);
  const dueDate = momentOnDay(days.due, stored.due, dueOnDay, timeZone);
  return days.start &&
    days.due &&
    startDate &&
    dueDate &&
    Date.parse(dueDate) < Date.parse(startDate)
    ? {
        startDate: startOnDay(days.start, timeZone),
        dueDate: dueOnDay(days.due, timeZone),
      }
    : { startDate, dueDate };
}

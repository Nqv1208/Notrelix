import type { AutomationScheduleInput } from "../types/workspace-automation-types";

/** A new schedule: every day at 09:00 in `timeZone`, a missed run catches up once (the server's default). */
export function defaultSchedule(timeZone: string): AutomationScheduleInput {
  return {
    repeat: "daily",
    time: "09:00",
    timeZone,
    days: [],
    missed: "catch-up",
  };
}

const CLOCK = /^([01]\d|2[0-3]):[0-5]\d$/;

export function isScheduleTime(time: string): boolean {
  return CLOCK.test(time);
}

export function isKnownTimeZone(timeZone: string): boolean {
  try {
    new Intl.DateTimeFormat("en", { timeZone });
    return true;
  } catch {
    return false;
  }
}

/** Whether the server would take this schedule: a clock time, a known zone, and at least one day when weekly. */
export function isScheduleReady(schedule: AutomationScheduleInput): boolean {
  return (
    isScheduleTime(schedule.time) &&
    isKnownTimeZone(schedule.timeZone) &&
    (schedule.repeat === "daily" || schedule.days.length > 0)
  );
}

/** The UTC offset of `zone` at `at`, in milliseconds. */
function offsetAt(at: number, zone: string): number {
  const p = Object.fromEntries(
    new Intl.DateTimeFormat("en-US", {
      timeZone: zone,
      hourCycle: "h23",
      year: "numeric",
      month: "numeric",
      day: "numeric",
      hour: "numeric",
      minute: "numeric",
      second: "numeric",
    })
      .formatToParts(new Date(at))
      .map((part) => [part.type, Number(part.value)]),
  ) as Record<string, number>;
  const local = Date.UTC(
    p.year!,
    p.month! - 1,
    p.day!,
    p.hour!,
    p.minute!,
    p.second!,
  );
  return local - Math.floor(at / 1000) * 1000;
}

/**
 * The UTC instant of a local wall time, as the server resolves it: a time that does not exist (the spring-forward gap)
 * runs at the same wall time read in the offset before the gap; a time that happens twice runs at its first occurrence.
 */
function wallToUtc(wall: number, zone: string): number {
  const before = offsetAt(wall - 86_400_000, zone);
  const after = offsetAt(wall + 86_400_000, zone);
  const valid = [before, after]
    .map((offset) => wall - offset)
    .filter((candidate) => offsetAt(candidate, zone) === wall - candidate);
  return valid.length > 0 ? Math.min(...valid) : wall - before;
}

/**
 * The first run strictly after `after`, as the server computes it from the saved schedule (a preview: the server
 * decides when the rule really runs). `null` when the schedule is not ready.
 */
export function nextScheduleRun(
  schedule: AutomationScheduleInput,
  after: Date,
): Date | null {
  if (!isScheduleReady(schedule)) return null;
  const [hours, minutes] = schedule.time.split(":").map(Number) as [
    number,
    number,
  ];
  const local = new Date(
    after.getTime() + offsetAt(after.getTime(), schedule.timeZone),
  );
  const startDay = Date.UTC(
    local.getUTCFullYear(),
    local.getUTCMonth(),
    local.getUTCDate(),
  );
  for (let offset = 0; offset <= 14; offset += 1) {
    const day = new Date(startDay + offset * 86_400_000);
    const iso = day.getUTCDay() === 0 ? 7 : day.getUTCDay();
    if (schedule.repeat === "weekly" && !schedule.days.includes(iso)) continue;
    const at = wallToUtc(
      Date.UTC(
        day.getUTCFullYear(),
        day.getUTCMonth(),
        day.getUTCDate(),
        hours,
        minutes,
      ),
      schedule.timeZone,
    );
    if (at > after.getTime()) return new Date(at);
  }
  return null;
}

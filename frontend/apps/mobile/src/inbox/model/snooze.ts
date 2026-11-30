import { copy } from "../copy";
import { clock, shortDate } from "./inbox-model";

export type SnoozeOptionId = keyof typeof copy.snoozeSheet.options;

export interface SnoozeOption {
  readonly id: SnoozeOptionId;
  readonly label: string;
  /** When the notification returns. */
  readonly until: string;
  /** "11:40", "Thứ Ba 08:30", "Thứ Hai 19/10". */
  readonly detail: string;
}

const HOUR = 60 * 60 * 1000;

function at(now: number, dayOffset: number, hour: number, minute = 0): Date {
  const date = new Date(now);
  date.setDate(date.getDate() + dayOffset);
  date.setHours(hour, minute, 0, 0);
  return date;
}

/**
 * The quick choices of the snooze sheet. "Chiều nay" and "Tối nay" show only
 * while they are at least an hour away (otherwise they would repeat "Sau 1 giờ").
 */
export function snoozeOptions(now: number): SnoozeOption[] {
  const labels = copy.snoozeSheet.options;
  const out: SnoozeOption[] = [];
  const hour = new Date(now + HOUR);
  out.push({
    id: "hour",
    label: labels.hour,
    until: hour.toISOString(),
    detail: clock(hour),
  });
  const afternoon = at(now, 0, 15);
  if (afternoon.getTime() - now >= HOUR)
    out.push({
      id: "afternoon",
      label: labels.afternoon,
      until: afternoon.toISOString(),
      detail: clock(afternoon),
    });
  const evening = at(now, 0, 19);
  if (evening.getTime() - now >= HOUR)
    out.push({
      id: "evening",
      label: labels.evening,
      until: evening.toISOString(),
      detail: clock(evening),
    });
  const tomorrow = at(now, 1, 8, 30);
  out.push({
    id: "tomorrow",
    label: labels.tomorrow,
    until: tomorrow.toISOString(),
    detail: `${copy.weekdays[tomorrow.getDay()]!} ${clock(tomorrow)}`,
  });
  // The next Monday that is not tomorrow.
  const today = new Date(now).getDay();
  let ahead = (8 - today) % 7 || 7;
  if (ahead === 1) ahead = 8;
  const week = at(now, ahead, 8, 30);
  out.push({
    id: "next-week",
    label: labels["next-week"],
    until: week.toISOString(),
    detail: `${copy.weekdays[week.getDay()]!} ${shortDate(week)}`,
  });
  return out;
}

/** The quick time choices of "Chọn ngày và giờ…". */
export const CUSTOM_SNOOZE_TIMES = [
  "08:00",
  "12:00",
  "15:00",
  "18:00",
  "20:00",
] as const;

/** The next days offered by "Chọn ngày và giờ…", today first. */
export function snoozeDays(now: number, count = 7): Date[] {
  return Array.from({ length: count }, (_, i) => at(now, i, 0));
}

export function snoozeAt(day: Date, time: string): Date {
  const [h, m] = time.split(":").map(Number);
  const date = new Date(day);
  date.setHours(h ?? 0, m ?? 0, 0, 0);
  return date;
}

/** "11:40 hôm nay", "08:30 ngày mai", "08:30 19/10": the words of the confirmation toast. */
export function snoozedWhen(until: string, now: number): string {
  const day = new Date(until);
  day.setHours(0, 0, 0, 0);
  const days = Math.round(
    (day.getTime() - new Date(new Date(now).setHours(0, 0, 0, 0)).getTime()) /
      (24 * HOUR),
  );
  const time = clock(until);
  if (days === 0) return copy.snoozedWhen.today(time);
  if (days === 1) return copy.snoozedWhen.tomorrow(time);
  return copy.snoozedWhen.date(time, shortDate(until));
}

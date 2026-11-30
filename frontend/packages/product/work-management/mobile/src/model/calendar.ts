/** Month grid and due-date presets of the due sheet (weeks start on Monday, as the board draws). */

export interface CalendarDay {
  readonly date: Date;
  readonly day: number;
  /** The day belongs to the month shown (else it is a grey filler day). */
  readonly inMonth: boolean;
}

/** Six Monday-first weeks covering `month` (0-based) of `year`. */
export function monthGrid(year: number, month: number): CalendarDay[][] {
  const first = new Date(year, month, 1);
  const offset = (first.getDay() + 6) % 7;
  const weeks: CalendarDay[][] = [];
  for (let week = 0; week < 6; week += 1) {
    const days: CalendarDay[] = [];
    for (let d = 0; d < 7; d += 1) {
      const date = new Date(year, month, 1 - offset + week * 7 + d);
      days.push({
        date,
        day: date.getDate(),
        inMonth: date.getMonth() === month,
      });
    }
    weeks.push(days);
  }
  return weeks;
}

export function sameDay(a: Date, b: Date): boolean {
  return (
    a.getFullYear() === b.getFullYear() &&
    a.getMonth() === b.getMonth() &&
    a.getDate() === b.getDate()
  );
}

/** The due moment of `day` at `time` (`HH:mm`), or at the start of the day when there is no time. */
export function dueFromDay(day: Date, time: string | null): string {
  const date = new Date(day.getFullYear(), day.getMonth(), day.getDate());
  if (time) {
    const [h, m] = time.split(":").map(Number);
    date.setHours(h ?? 0, m ?? 0, 0, 0);
  }
  return date.toISOString();
}

export type DuePresetId = "today" | "tomorrow" | "end-of-week" | "next-week";

/** The day each quick chip points at: today, tomorrow, this Sunday, next Monday. */
export function presetDay(id: DuePresetId, now: number): Date {
  const today = new Date(now);
  const day = new Date(today.getFullYear(), today.getMonth(), today.getDate());
  const untilSunday = (7 - day.getDay()) % 7;
  const untilMonday = (8 - day.getDay()) % 7 || 7;
  const add = {
    today: 0,
    tomorrow: 1,
    "end-of-week": untilSunday,
    "next-week": untilMonday,
  }[id];
  day.setDate(day.getDate() + add);
  return day;
}

export const TIME_CHOICES = ["09:00", "12:00", "17:00", "18:00"] as const;

/** `HH:mm` of an ISO moment when it has a time of day, else null. */
export function timeOf(iso: string | null): string | null {
  if (!iso) return null;
  const date = new Date(iso);
  if (Number.isNaN(date.getTime())) return null;
  if (date.getHours() === 0 && date.getMinutes() === 0) return null;
  const two = (n: number) => String(n).padStart(2, "0");
  return `${two(date.getHours())}:${two(date.getMinutes())}`;
}

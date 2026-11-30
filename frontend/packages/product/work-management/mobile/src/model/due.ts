import {
  describeMyWorkDue,
  type MyWorkDue,
} from "@notrelix/features-workspace/core";
import { copy } from "../copy";

export interface DueLabel {
  readonly text: string;
  readonly tone: "danger" | "normal" | "none";
  readonly kind: MyWorkDue["kind"];
}

/** The word a row shows for a due moment: "Quá hạn 3 ngày", "17:00", "Hôm nay", "Thứ Tư", "09/10". */
export function dueLabel(dueAt: string | null, now: number): DueLabel {
  const due = describeMyWorkDue(dueAt, now);
  switch (due.kind) {
    default:
      return { text: "", tone: "none", kind: "none" };
    case "overdue":
      return {
        text: copy.due.overdue(due.daysOverdue),
        tone: "danger",
        kind: "overdue",
      };
    case "today":
      return {
        text: due.time ?? copy.due.today,
        tone: "normal",
        kind: "today",
      };
    case "upcoming": {
      const days = Math.round(
        (startOfDay(Date.parse(dueAt!)) - startOfDay(now)) / DAY,
      );
      return {
        text:
          days === 1
            ? copy.due.tomorrow
            : days < 7
              ? copy.weekdays[due.weekday]!
              : due.shortDate,
        tone: "normal",
        kind: "upcoming",
      };
    }
  }
}

/** `dd/MM · Quá hạn` style of the item detail chip. */
export function dueChipLabel(dueAt: string | null, now: number): string {
  const due = describeMyWorkDue(dueAt, now);
  if (due.kind === "none") return copy.item.noDue;
  return due.kind === "overdue"
    ? `${due.shortDate} · ${copy.item.overdueSuffix}`
    : due.time
      ? `${due.shortDate} ${due.time}`
      : due.shortDate;
}

const DAY = 24 * 60 * 60 * 1000;

function startOfDay(time: number): number {
  const date = new Date(time);
  date.setHours(0, 0, 0, 0);
  return date.getTime();
}

/** ISO moment at the start of the local day `days` after `from`, keeping the time of day of `dueAt` when it has one. */
export function shiftDay(from: number, days: number): string {
  const date = new Date(startOfDay(from));
  date.setDate(date.getDate() + days);
  return date.toISOString();
}

/** "Hoãn": the day after today, or after the current due day when that is still ahead. */
export function postponedDueAt(dueAt: string | null, now: number): string {
  const due = dueAt ? Date.parse(dueAt) : Number.NaN;
  const base = Number.isNaN(due) ? now : Math.max(due, now);
  const date = new Date(startOfDay(base));
  date.setDate(date.getDate() + 1);
  if (!Number.isNaN(due) && startOfDay(due) >= startOfDay(now)) {
    const original = new Date(due);
    date.setHours(original.getHours(), original.getMinutes(), 0, 0);
  }
  return date.toISOString();
}

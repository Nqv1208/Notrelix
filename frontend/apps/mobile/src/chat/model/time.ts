import { dayKeyOf, previousDayKey } from "@notrelix/features-chat/core";
import { copy } from "../copy";

const WEEKDAYS = [
  "Chủ nhật",
  "Thứ Hai",
  "Thứ Ba",
  "Thứ Tư",
  "Thứ Năm",
  "Thứ Sáu",
  "Thứ Bảy",
] as const;

const two = (n: number) => String(n).padStart(2, "0");

/** HH:mm of an instant in the viewer's zone. */
export function clockText(iso: string): string {
  const date = new Date(iso);
  return `${two(date.getHours())}:${two(date.getMinutes())}`;
}

const MINUTE = 60_000;
const HOUR = 60 * MINUTE;

/**
 * The time of a list row: "12 phút" and "1 giờ" for the last hours, the clock
 * for the rest of today, "Hôm qua", the weekday inside a week, else the date.
 */
export function listTimeLabel(iso: string, now: number): string {
  const at = Date.parse(iso);
  const diff = Math.max(0, now - at);
  if (diff < HOUR) return `${Math.max(1, Math.floor(diff / MINUTE))} phút`;
  const today = dayKeyOf(new Date(now).toISOString());
  const day = dayKeyOf(iso);
  if (day === today) {
    return diff < 6 * HOUR ? `${Math.floor(diff / HOUR)} giờ` : clockText(iso);
  }
  if (day === previousDayKey(today)) return copy.channel.yesterday;
  if (diff < 7 * 24 * HOUR) return WEEKDAYS[new Date(at).getDay()]!;
  const date = new Date(at);
  return `${two(date.getDate())}/${two(date.getMonth() + 1)}`;
}

/** "3 phút trước" style, for "Mới nhất … trước" under a thread. */
export function agoText(iso: string, now: number): string {
  const diff = Math.max(0, now - Date.parse(iso));
  if (diff < HOUR)
    return `${Math.max(1, Math.floor(diff / MINUTE))} phút trước`;
  if (diff < 24 * HOUR) return `${Math.floor(diff / HOUR)} giờ trước`;
  return `${Math.floor(diff / (24 * HOUR))} ngày trước`;
}

/** The label of a day separator: "Hôm nay", "Hôm qua", else "Thứ Hai, 12/10". */
export function dayLabel(dayKey: string, now: number): string {
  const today = dayKeyOf(new Date(now).toISOString());
  if (dayKey === today) return copy.channel.today;
  if (dayKey === previousDayKey(today)) return copy.channel.yesterday;
  const [year, month, day] = dayKey.split("-").map(Number) as [
    number,
    number,
    number,
  ];
  const weekday =
    WEEKDAYS[new Date(Date.UTC(year, month - 1, day, 12)).getUTCDay()]!;
  const sameYear = String(year) === today.slice(0, 4);
  return `${weekday}, ${two(day)}/${two(month)}${sameYear ? "" : `/${year}`}`;
}

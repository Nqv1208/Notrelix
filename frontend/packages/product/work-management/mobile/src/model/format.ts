import { copy } from "../copy";

/** "Chào buổi sáng" by the local hour. */
export function greetingFor(now: number): string {
  const hour = new Date(now).getHours();
  return hour < 12
    ? copy.greeting.morning
    : hour < 18
      ? copy.greeting.afternoon
      : copy.greeting.evening;
}

/** The given name a greeting uses: the last word of a Vietnamese full name. */
export function givenName(fullName: string): string {
  const parts = fullName.trim().split(/\s+/);
  return parts[parts.length - 1] ?? "";
}

/** "Thứ Hai, 12 tháng 10". */
export function dateLine(now: number): string {
  const date = new Date(now);
  return `${copy.weekdays[date.getDay()]}, ${date.getDate()} tháng ${date.getMonth() + 1}`;
}

/** "12 phút trước", "2 giờ trước", "Hôm qua", else dd/MM. */
export function agoText(iso: string, now: number): string {
  const time = Date.parse(iso);
  if (Number.isNaN(time)) return "";
  const minutes = Math.max(0, Math.round((now - time) / 60_000));
  if (minutes < 1) return "Vừa xong";
  if (minutes < 60) return `${minutes} phút trước`;
  const hours = Math.floor(minutes / 60);
  if (hours < 24) return `${hours} giờ trước`;
  const days = Math.floor(hours / 24);
  if (days === 1) return "Hôm qua";
  const date = new Date(time);
  const two = (n: number) => String(n).padStart(2, "0");
  return `${two(date.getDate())}/${two(date.getMonth() + 1)}`;
}

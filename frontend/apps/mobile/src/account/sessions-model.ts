import type { AccountSession } from "@notrelix/features-account/core";

const KIND_LABEL = {
  phone: "Điện thoại",
  tablet: "Máy tính bảng",
  desktop: "Máy tính",
} as const;

/** Active sign-ins only: this device first, then the most recent. */
export function activeSessions(
  sessions: readonly AccountSession[],
): AccountSession[] {
  return sessions
    .filter((session) => session.status === "active")
    .sort(
      (a, b) =>
        Number(b.isCurrent) - Number(a.isCurrent) ||
        b.createdAt.localeCompare(a.createdAt),
    );
}

const pad = (n: number) => String(n).padStart(2, "0");

/** "hôm nay 09:05", "hôm qua 16:20", else "30/11/2026" (device time zone). */
export function whenVi(iso: string, now: number): string {
  const at = new Date(iso);
  if (Number.isNaN(at.getTime())) return "";
  const day = (d: Date) =>
    new Date(d.getFullYear(), d.getMonth(), d.getDate()).getTime();
  const days = Math.round((day(new Date(now)) - day(at)) / 86_400_000);
  const clock = `${pad(at.getHours())}:${pad(at.getMinutes())}`;
  if (days === 0) return `hôm nay ${clock}`;
  if (days === 1) return `hôm qua ${clock}`;
  return `${pad(at.getDate())}/${pad(at.getMonth() + 1)}/${at.getFullYear()}`;
}

export function sessionSubtitle(session: AccountSession, now: number): string {
  return [
    KIND_LABEL[session.kind],
    `đăng nhập ${whenVi(session.createdAt, now)}`,
    session.ipAddress,
  ]
    .filter(Boolean)
    .join(" · ");
}

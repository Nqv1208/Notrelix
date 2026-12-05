import type { CardActivity, CardUpdate } from "@notrelix/work-management-core";

/** `10:05` for today, `12/10 10:05` for another day. */
export function threadTime(iso: string, now: number): string {
  const time = new Date(iso);
  if (Number.isNaN(time.getTime())) return "";
  const two = (n: number) => String(n).padStart(2, "0");
  const clock = `${two(time.getHours())}:${two(time.getMinutes())}`;
  const today = new Date(now);
  const sameDay =
    time.getFullYear() === today.getFullYear() &&
    time.getMonth() === today.getMonth() &&
    time.getDate() === today.getDate();
  return sameDay
    ? clock
    : `${two(time.getDate())}/${two(time.getMonth() + 1)} ${clock}`;
}

/** What a history line says after the actor: "đổi Hạn chót 12/10 → 09/10". */
export function activitySentence(event: CardActivity): string {
  const head = event.verb
    ? [event.verb, event.target].filter(Boolean).join(" ")
    : event.action;
  const detail = event.detail;
  if (detail?.kind === "diff") return `${head} ${detail.from} → ${detail.to}`;
  if (detail?.kind === "file") return `${head} ${detail.name}`;
  if (detail?.kind === "link") return `${head} ${detail.key}`;
  return head;
}

/** Comments in thread order (oldest first), without the placeholders of deleted ones. */
export function visibleComments(updates: readonly CardUpdate[]): CardUpdate[] {
  return updates.filter((update) => !update.deleted);
}

/** `PDF · 2,4 MB`: the kind and size a file chip shows. */
export function fileCaption(file: {
  readonly name: string;
  readonly size: number;
  readonly contentType: string;
}): string {
  const extension = file.name.includes(".")
    ? file.name.split(".").pop()!.toUpperCase()
    : (file.contentType.split("/").pop() ?? "").toUpperCase();
  const kb = file.size / 1024;
  const size =
    kb >= 1024
      ? `${(kb / 1024).toFixed(1).replace(".", ",")} MB`
      : `${Math.max(1, Math.round(kb))} KB`;
  return [extension, size].filter(Boolean).join(" · ");
}

import * as React from "react";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogTitle,
  cn,
} from "@notrelix/ui-web";
import { formatCopy } from "../shell/shell-models";
import { FOCUS } from "../spaces/space-page-parts";
import {
  BILLING_BTN,
  BILLING_BTN_PRIMARY,
  CARD,
  DIALOG_OVERLAY,
  DIALOG_PANEL,
  InfoNote,
} from "./../billing/billing-parts";
import type { IntegrationsCopy } from "./integrations.copy";

export type CalendarDirection = "Push" | "Pull" | "Both";
export type CalendarSyncStatus = "idle" | "syncing" | "failed" | "rate-limited";

export interface CalendarOption {
  readonly id: string;
  readonly name: string;
}

export interface CalendarConflictView {
  readonly linkId: string;
  readonly providerTitle: string | null;
  readonly providerDueDate: string | null;
}

/** One calendar binding as the producer reports it, with the times already formatted for the reader. */
export interface CalendarBindingView {
  readonly calendarId: string | null;
  readonly direction: CalendarDirection;
  readonly status: CalendarSyncStatus;
  readonly lastSyncedAt: string | null;
  readonly linkedCount: number;
  readonly errorCode: string | null;
  /** Until when the provider asks to wait, formatted; null otherwise. */
  readonly time: string | null;
  readonly conflicts: readonly CalendarConflictView[];
}

export interface CalendarSectionProps {
  readonly copy: IntegrationsCopy;
  readonly calendars:
    | { readonly state: "loading" | "error" }
    | { readonly state: "ready"; readonly options: readonly CalendarOption[] };
  readonly binding: CalendarBindingView | null;
  readonly saving: boolean;
  readonly syncBusy: boolean;
  readonly onSave: (calendarId: string, direction: CalendarDirection) => void;
  readonly onSync: () => void;
  readonly onReloadCalendars: () => void;
}

const FIELD = "flex flex-col gap-1.5";
const LABEL = "text-crumb leading-[1.45] font-semibold text-foreground";
const SMALL =
  "block text-caption tracking-normal leading-[1.45] text-meta-foreground";
const SELECT =
  "h-8 w-full max-w-[420px] rounded-[7px] border border-line bg-popover px-2 text-compact leading-[1.45] text-foreground outline-none focus-visible:ring-2 focus-visible:ring-focus-ring dark:bg-card";
const TAG =
  "inline-flex h-[22px] items-center rounded-full px-2.5 text-caption leading-none font-semibold";
const TAG_TONE = {
  ok: "bg-success text-success-text",
  warn: "bg-warning text-warning-text",
  err: "bg-destructive/10 text-danger-text",
  neutral: "bg-muted text-muted-foreground",
} as const;

const DIRECTIONS: readonly CalendarDirection[] = ["Push", "Pull", "Both"];

function directionLabel(copy: IntegrationsCopy, d: CalendarDirection): string {
  return d === "Push"
    ? copy.calendar.push
    : d === "Pull"
      ? copy.calendar.pull
      : copy.calendar.both;
}

function reasonOf(copy: IntegrationsCopy, code: string | null): string {
  const reasons = copy.calendar.reasons as Record<string, string>;
  return (code && reasons[code]) || reasons.other || "";
}

/**
 * The calendar link of a Google connection (board Int-Calendar): the calendar to read, the sync direction, the sync health with
 * Sync now, and the events whose calendar copy differs from Notrelix. The form grows in place: the chosen calendar and direction
 * stay on screen while they are saved; nothing swaps.
 */
export function CalendarLinkSection(props: CalendarSectionProps) {
  const { copy, binding } = props;
  const c = copy.calendar;
  const [calendarId, setCalendarId] = React.useState(binding?.calendarId ?? "");
  const [direction, setDirection] = React.useState<CalendarDirection>(
    binding?.direction ?? "Both",
  );
  // What the producer holds wins when it changes (a save, another admin); the form follows it.
  React.useEffect(() => {
    setCalendarId(binding?.calendarId ?? "");
    setDirection(binding?.direction ?? "Both");
  }, [binding?.calendarId, binding?.direction]);

  const options =
    props.calendars.state === "ready" ? props.calendars.options : [];
  const known = options.some((o) => o.id === calendarId);
  const dirty =
    calendarId !== (binding?.calendarId ?? "") ||
    direction !== (binding?.direction ?? "Both");
  const canSave = calendarId !== "" && (binding === null || dirty);
  const status = binding?.status ?? "idle";
  const syncing = status === "syncing";
  const syncBlockedNote =
    binding === null || binding.calendarId === null
      ? c.syncNowNoCalendar
      : binding.direction === "Push"
        ? c.syncNowPush
        : null;
  const conflictCount = binding?.conflicts.length ?? 0;

  const tag =
    status === "syncing"
      ? [c.syncing, TAG_TONE.neutral]
      : status === "failed"
        ? [c.failed, TAG_TONE.err]
        : status === "rate-limited"
          ? [c.rateLimited, TAG_TONE.warn]
          : conflictCount > 0
            ? [c.conflicts, TAG_TONE.warn]
            : [c.idle, TAG_TONE.ok];
  const note =
    status === "syncing"
      ? c.syncingNote
      : status === "failed"
        ? formatCopy(c.failedNote, {
            reason: reasonOf(copy, binding?.errorCode ?? null),
          })
        : status === "rate-limited"
          ? formatCopy(c.rateLimitedNote, { time: binding?.time ?? "" })
          : conflictCount > 0
            ? formatCopy(c.conflictNote, { count: String(conflictCount) })
            : binding?.lastSyncedAt
              ? formatCopy(c.idleNote, {
                  time: binding.lastSyncedAt,
                  count: String(binding.linkedCount),
                })
              : formatCopy(c.neverSynced, {
                  count: String(binding?.linkedCount ?? 0),
                });

  return (
    <div
      className="grid grid-cols-[minmax(0,1fr)_300px] items-start gap-5 max-md:grid-cols-1"
      data-f="calendar-link"
    >
      <div className="flex min-w-0 flex-col gap-4">
        <section className={cn(CARD, "flex flex-col gap-4 p-4")}>
          <h3 className="m-0 text-nav leading-[1.45] font-semibold text-foreground">
            {c.heading}
          </h3>
          <div className={FIELD}>
            <label htmlFor="calendar-account" className={LABEL}>
              {c.account}
            </label>
            <select
              id="calendar-account"
              value={calendarId}
              disabled={props.calendars.state !== "ready" || props.saving}
              onChange={(event) => setCalendarId(event.target.value)}
              className={SELECT}
            >
              <option value="">
                {props.calendars.state === "loading"
                  ? c.accountLoading
                  : c.accountPlaceholder}
              </option>
              {!known && calendarId !== "" ? (
                <option value={calendarId}>{calendarId}</option>
              ) : null}
              {options.map((option) => (
                <option key={option.id} value={option.id}>
                  {option.name}
                </option>
              ))}
            </select>
            {props.calendars.state === "error" ? (
              <span role="alert" className={SMALL}>
                {c.accountError}{" "}
                <button
                  type="button"
                  onClick={props.onReloadCalendars}
                  className="text-primary underline"
                >
                  {copy.retry}
                </button>
              </span>
            ) : null}
          </div>
          <div className={FIELD}>
            <span className={LABEL} id="calendar-direction">
              {c.direction}
            </span>
            <div
              role="group"
              aria-labelledby="calendar-direction"
              className="inline-flex w-fit overflow-hidden rounded-[7px] border border-line"
            >
              {DIRECTIONS.map((d) => (
                <button
                  key={d}
                  type="button"
                  aria-pressed={direction === d}
                  disabled={props.saving}
                  onClick={() => setDirection(d)}
                  className={cn(
                    "h-8 border-r border-line px-3 text-compact leading-[1.45] font-medium last:border-r-0",
                    FOCUS,
                    direction === d
                      ? "bg-accent text-foreground"
                      : "bg-popover text-meta-foreground dark:bg-card",
                  )}
                >
                  {directionLabel(copy, d)}
                </button>
              ))}
            </div>
            <span className={SMALL}>{c.help}</span>
          </div>
          <div>
            <button
              type="button"
              disabled={!canSave || props.saving}
              onClick={() => props.onSave(calendarId, direction)}
              className={BILLING_BTN_PRIMARY}
            >
              {props.saving ? c.saving : c.save}
            </button>
          </div>
        </section>
        {conflictCount > 0 ? (
          <section
            aria-label={c.conflicts}
            data-f="calendar-conflicts"
            className={cn(CARD, "flex flex-col gap-3 p-4")}
          >
            {binding?.conflicts.map((conflict) => (
              <div key={conflict.linkId} className="flex flex-col gap-2">
                <div className="flex flex-wrap items-center gap-2">
                  <b className="text-compact leading-[1.45] text-foreground">
                    {conflict.providerTitle ?? "—"}
                  </b>
                  <span className={cn(TAG, TAG_TONE.ok)}>{c.conflictTag}</span>
                </div>
                <div
                  role="status"
                  className="rounded-[10px] border border-warning-text/40 bg-warning-subtle px-3.5 py-3 text-compact leading-[1.5] text-foreground"
                >
                  {c.conflictBanner}
                  {conflict.providerDueDate ? (
                    <span className={cn(SMALL, "mt-1")}>
                      {formatCopy(c.conflictProvider, {
                        title: conflict.providerTitle ?? "—",
                        date: conflict.providerDueDate,
                      })}
                    </span>
                  ) : null}
                </div>
              </div>
            ))}
          </section>
        ) : null}
      </div>
      <aside className={cn(CARD, "flex flex-col gap-3 p-4")}>
        <h3 className="m-0 text-nav leading-[1.45] font-semibold text-foreground">
          {c.syncHeading}
        </h3>
        <div role="status" className="flex flex-col gap-2">
          <span className={cn(TAG, tag[1] as string, "w-fit")}>{tag[0]}</span>
          {syncing ? (
            <div
              aria-hidden="true"
              className="h-1 overflow-hidden rounded-full bg-muted"
            >
              <i className="block h-full w-1/3 animate-pulse rounded-full bg-primary" />
            </div>
          ) : null}
          <p className="m-0 text-crumb leading-[1.5] text-meta-foreground">
            {note}
          </p>
        </div>
        <div className="flex flex-col gap-1.5">
          <button
            type="button"
            disabled={
              syncing ||
              status === "rate-limited" ||
              props.syncBusy ||
              syncBlockedNote !== null
            }
            onClick={props.onSync}
            className={cn(BILLING_BTN_PRIMARY, "w-fit")}
          >
            {c.syncNow}
          </button>
          {syncBlockedNote ? (
            <span className={SMALL}>{syncBlockedNote}</span>
          ) : null}
        </div>
      </aside>
    </div>
  );
}

/** The header action that opens the unlink confirmation. */
export function CalendarUnlinkButton(props: {
  readonly copy: IntegrationsCopy;
  readonly onClick: () => void;
}) {
  return (
    <button
      type="button"
      aria-haspopup="dialog"
      onClick={props.onClick}
      className={BILLING_BTN}
    >
      {props.copy.calendar.unlink}
    </button>
  );
}

export interface CalendarUnlinkDialogProps {
  readonly copy: IntegrationsCopy;
  readonly open: boolean;
  /** The calendar the link reads, named in the dialog. */
  readonly name: string;
  readonly linkedCount: number;
  readonly submitting: boolean;
  readonly onConfirm: () => void;
  readonly onClose: () => void;
}

/** The confirmation of unlinking (board Int-Var-Calendar-Remove): what stops and what stays. */
export function CalendarUnlinkDialog(props: CalendarUnlinkDialogProps) {
  const d = props.copy.calendar.unlinkDialog;
  return (
    <Dialog
      open={props.open}
      onOpenChange={(next) => (next ? undefined : props.onClose())}
    >
      <DialogContent
        showCloseButton={false}
        role="alertdialog"
        overlayClassName={DIALOG_OVERLAY}
        aria-describedby="calendar-unlink-d"
        className={cn(DIALOG_PANEL, "top-[110px] w-[520px]")}
      >
        <div className="border-b border-line px-5 py-3.5">
          <DialogTitle className="m-0 text-sheet-title leading-[1.45] font-[650] text-foreground">
            {d.title}
          </DialogTitle>
        </div>
        <div className="flex flex-col gap-2.5 px-5 pt-3.5 pb-4">
          <DialogDescription
            id="calendar-unlink-d"
            className="m-0 text-nav leading-[1.55] text-foreground"
          >
            {formatCopy(d.body, { name: props.name })}
          </DialogDescription>
          <InfoNote>
            {formatCopy(d.keep, { count: String(props.linkedCount) })}
          </InfoNote>
        </div>
        <div className="flex items-center justify-end gap-2 border-t border-line px-5 py-3">
          <button type="button" onClick={props.onClose} className={BILLING_BTN}>
            {d.cancel}
          </button>
          <button
            type="button"
            disabled={props.submitting}
            onClick={props.onConfirm}
            className="inline-flex h-8 items-center gap-1.5 rounded-[7px] border border-destructive bg-destructive px-3 text-compact leading-[1.45] font-semibold whitespace-nowrap text-white outline-none focus-visible:ring-2 focus-visible:ring-focus-ring disabled:opacity-60"
          >
            {d.confirm}
          </button>
        </div>
      </DialogContent>
    </Dialog>
  );
}

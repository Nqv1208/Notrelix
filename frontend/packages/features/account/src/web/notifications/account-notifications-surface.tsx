import * as React from "react";
import { Check } from "lucide-react";
import { Skeleton, cn } from "@notrelix/ui-web";
import {
  BTN_PRIMARY,
  FOCUS,
  LoadError,
  Note,
  PageHead,
  SELECT_SM,
  Toast,
  Toggle,
} from "../shared/account-parts";
import {
  fillCopy,
  type AccountSaveStatus,
} from "../shared/account-surface-model";
import type { AccountNotificationsCopy } from "./account-notifications.copy";

export const NOTIFICATION_EVENTS = [
  "assigned",
  "mention",
  "approval",
  "overdue",
  "watching",
  "invitation",
  "digest",
] as const;
export type AccountNotificationEvent = (typeof NOTIFICATION_EVENTS)[number];

/** The channels the producer delivers on; mobile is a later decision. */
export const NOTIFICATION_CHANNELS = ["inApp", "email"] as const;
export type AccountNotificationChannel = (typeof NOTIFICATION_CHANNELS)[number];

export type AccountChannelChoice = Record<AccountNotificationChannel, boolean>;

export type AccountQuietHoursDays = "weekdays" | "every-day";

/** Daily quiet hours: "HH:mm" in the person's profile time zone. */
export interface AccountQuietHours {
  readonly enabled: boolean;
  readonly from: string;
  readonly to: string;
  readonly days: AccountQuietHoursDays;
}

/**
 * The values the notifications page edits and saves: the person's choices
 * (one matrix for every workspace) and quiet hours, with the version the save must quote (`expectedVersion`).
 */
export interface AccountNotificationValues {
  readonly version: number;
  readonly rows: Readonly<
    Record<AccountNotificationEvent, Readonly<AccountChannelChoice>>
  >;
  readonly quietHours: AccountQuietHours;
  /** End of a running pause (ISO instant): email is held until then; null when not paused. */
  readonly pausedUntil: string | null;
}

/** The lengths a pause starts with, in minutes. */
export const PAUSE_PRESET_MINUTES = [60, 240, 1440, 10080] as const;

/** Every half hour of the day; a saved time off that grid is kept as its own option. */
export const QUIET_HOUR_TIMES: readonly string[] = Array.from(
  { length: 48 },
  (_, index) =>
    `${String(Math.floor(index / 2)).padStart(2, "0")}:${index % 2 ? "30" : "00"}`,
);

export type AccountNotificationsState =
  | { readonly status: "loading" }
  | { readonly status: "error" }
  | {
      readonly status: "ready";
      readonly values: AccountNotificationValues;
      /** The member's name for the mention note. */
      readonly personName: string;
      /** The profile time zone as an offset ("GMT+7") for the quiet hours hint. */
      readonly timezoneLabel: string;
    };

export interface AccountNotificationsSurfaceProps {
  readonly copy: AccountNotificationsCopy;
  readonly preferences: AccountNotificationsState;
  readonly save: AccountSaveStatus;
  readonly onSave: (values: AccountNotificationValues) => void;
  readonly onRetry: () => void;
}

function Checkbox({
  checked,
  label,
  disabled,
  onChange,
}: {
  checked: boolean;
  label: string;
  disabled: boolean;
  onChange: (next: boolean) => void;
}) {
  return (
    <button
      type="button"
      role="checkbox"
      aria-checked={checked}
      aria-label={label}
      disabled={disabled}
      onClick={() => onChange(!checked)}
      className={cn(
        "relative mx-auto box-border grid size-5 place-items-center rounded-[5px] border-[1.5px] p-0 disabled:cursor-not-allowed disabled:opacity-70 max-md:after:absolute max-md:after:-inset-3.5 max-md:after:content-['']",
        checked
          ? "border-primary bg-primary text-primary-foreground"
          : "border-meta-foreground bg-popover text-primary-foreground dark:bg-card",
        FOCUS,
      )}
    >
      <Check
        aria-hidden="true"
        strokeWidth={2.6}
        className={cn("size-[13px]", checked ? "visible" : "invisible")}
      />
    </button>
  );
}

function Matrix({
  copy,
  values,
  personName,
  saving,
  onChange,
}: {
  copy: AccountNotificationsCopy;
  values: AccountNotificationValues;
  personName: string;
  saving: boolean;
  onChange: (
    event: AccountNotificationEvent,
    channel: AccountNotificationChannel,
    next: boolean,
  ) => void;
}) {
  return (
    <table
      aria-label={copy.matrixLabel}
      data-f="mx"
      className="w-full border-separate border-spacing-0 rounded-[12px] border border-line bg-popover dark:bg-card"
    >
      <thead>
        <tr>
          <th
            scope="col"
            className="h-[38px] rounded-tl-[12px] bg-background px-3.5 text-left text-xs leading-[1.45] font-semibold text-meta-foreground"
          >
            {copy.when}
          </th>
          {NOTIFICATION_CHANNELS.map((channel, index) => (
            <th
              key={channel}
              scope="col"
              className={cn(
                "h-[38px] w-[17%] bg-background px-3.5 text-center text-xs leading-[1.45] font-semibold text-meta-foreground max-sm:w-16 max-sm:px-1",
                index === NOTIFICATION_CHANNELS.length - 1 &&
                  "rounded-tr-[12px]",
              )}
            >
              {copy.channels[channel]}
            </th>
          ))}
        </tr>
      </thead>
      <tbody>
        {NOTIFICATION_EVENTS.map((event) => {
          const title = copy.events[event];
          const note =
            event in copy.eventNotes
              ? copy.eventNotes[event as keyof typeof copy.eventNotes]
              : null;
          return (
            <tr key={event}>
              <th
                scope="row"
                className="border-t border-line px-3.5 py-[7px] text-left text-nav leading-[1.45] font-medium text-foreground max-sm:px-2"
              >
                {title}
                {note ? (
                  <small className="block text-xs leading-[1.45] font-normal text-meta-foreground">
                    {fillCopy(note, { name: personName })}
                  </small>
                ) : null}
              </th>
              {NOTIFICATION_CHANNELS.map((channel) => (
                <td
                  key={channel}
                  className="w-[17%] border-t border-line px-3.5 py-[7px] text-center max-sm:w-16 max-sm:px-1"
                >
                  <Checkbox
                    checked={values.rows[event][channel]}
                    disabled={saving}
                    label={fillCopy(copy.cellLabel, {
                      event: title,
                      channel: copy.channels[channel],
                    })}
                    onChange={(next) => onChange(event, channel, next)}
                  />
                </td>
              ))}
            </tr>
          );
        })}
      </tbody>
    </table>
  );
}

function TimeSelect({
  id,
  value,
  disabled,
  onChange,
}: {
  id: string;
  value: string;
  disabled: boolean;
  onChange: (next: string) => void;
}) {
  const times = QUIET_HOUR_TIMES.includes(value)
    ? QUIET_HOUR_TIMES
    : [...QUIET_HOUR_TIMES, value].sort();
  return (
    <select
      id={id}
      value={value}
      disabled={disabled}
      onChange={(event) => onChange(event.target.value)}
      className={cn(SELECT_SM, "min-w-[110px]")}
    >
      {times.map((time) => (
        <option key={time} value={time}>
          {time}
        </option>
      ))}
    </select>
  );
}

/** Quiet hours: the switch, the window and the days. */
function QuietHours({
  copy,
  value,
  timezoneLabel,
  saving,
  onChange,
}: {
  copy: AccountNotificationsCopy;
  value: AccountQuietHours;
  timezoneLabel: string;
  saving: boolean;
  onChange: (next: AccountQuietHours) => void;
}) {
  const id = React.useId();
  const field = "flex flex-col gap-1";
  const label = "text-xs leading-[1.45] font-semibold text-muted-foreground";
  return (
    <div
      data-f="quiet"
      className="rounded-[12px] border border-line bg-popover dark:bg-card"
    >
      <div className="flex items-start gap-[18px] px-[18px] py-4 max-sm:gap-3 max-sm:px-3.5">
        <div className="min-w-0 flex-1">
          <b
            id={`${id}-t`}
            className="block text-body leading-[1.45] font-semibold text-foreground"
          >
            {copy.quietHours.title}
          </b>
          <p
            id={`${id}-d`}
            className="mt-1 mb-0 max-w-[64ch] text-crumb leading-[1.55] text-muted-foreground"
          >
            {copy.quietHours.description}
          </p>
          <div className="mt-2.5 flex flex-wrap items-end gap-2.5">
            <div className={field}>
              <label htmlFor={`${id}-from`} className={label}>
                {copy.quietHours.from}
              </label>
              <TimeSelect
                id={`${id}-from`}
                value={value.from}
                disabled={saving}
                onChange={(from) => onChange({ ...value, from })}
              />
            </div>
            <div className={field}>
              <label htmlFor={`${id}-to`} className={label}>
                {copy.quietHours.to}
              </label>
              <TimeSelect
                id={`${id}-to`}
                value={value.to}
                disabled={saving}
                onChange={(to) => onChange({ ...value, to })}
              />
            </div>
            <div className={field}>
              <label htmlFor={`${id}-days`} className={label}>
                {copy.quietHours.days}
              </label>
              <select
                id={`${id}-days`}
                value={value.days}
                disabled={saving}
                onChange={(event) =>
                  onChange({
                    ...value,
                    days: event.target.value as AccountQuietHoursDays,
                  })
                }
                className={cn(SELECT_SM, "min-w-[180px]")}
              >
                <option value="weekdays">{copy.quietHours.weekdays}</option>
                <option value="every-day">{copy.quietHours.everyDay}</option>
              </select>
            </div>
            <span className="pb-[7px] text-xs leading-[1.5] text-meta-foreground">
              {fillCopy(copy.quietHours.zone, { zone: timezoneLabel })}
            </span>
          </div>
        </div>
        <div className="flex shrink-0 items-center gap-2 pt-0.5">
          <span
            aria-hidden="true"
            className="text-crumb font-medium text-meta-foreground"
          >
            {value.enabled ? copy.quietHours.on : copy.quietHours.off}
          </span>
          <Toggle
            checked={value.enabled}
            disabled={saving}
            aria-labelledby={`${id}-t`}
            aria-describedby={`${id}-d`}
            onChange={(enabled) => onChange({ ...value, enabled })}
          />
        </div>
      </div>
    </div>
  );
}

/** The pause switch: off, or on with a length; the saved end stays as its own option until another is chosen. */
function Pause({
  copy,
  until,
  saving,
  onChange,
}: {
  copy: AccountNotificationsCopy;
  until: string | null;
  saving: boolean;
  onChange: (next: string | null) => void;
}) {
  const id = React.useId();
  const from = (minutes: number) =>
    new Date(Date.now() + minutes * 60_000).toISOString();
  const on = until !== null && Date.parse(until) > Date.now();
  const end = on
    ? new Intl.DateTimeFormat(undefined, {
        dateStyle: "medium",
        timeStyle: "short",
      }).format(new Date(until))
    : "";
  return (
    <div
      data-f="pause"
      className="rounded-[12px] border border-line bg-popover dark:bg-card"
    >
      <div className="flex items-start gap-[18px] px-[18px] py-4 max-sm:gap-3 max-sm:px-3.5">
        <div className="min-w-0 flex-1">
          <b
            id={`${id}-t`}
            className="block text-body leading-[1.45] font-semibold text-foreground"
          >
            {copy.pause.title}
          </b>
          <p
            id={`${id}-d`}
            className="mt-1 mb-0 max-w-[64ch] text-crumb leading-[1.55] text-muted-foreground"
          >
            {copy.pause.description}
          </p>
          {on ? (
            <div className="mt-2.5 flex flex-wrap items-end gap-2.5">
              <div className="flex flex-col gap-1">
                <label
                  htmlFor={`${id}-for`}
                  className="text-xs leading-[1.45] font-semibold text-muted-foreground"
                >
                  {copy.pause.length}
                </label>
                <select
                  id={`${id}-for`}
                  value="keep"
                  disabled={saving}
                  onChange={(event) => {
                    const minutes = Number(event.target.value);
                    if (minutes > 0) onChange(from(minutes));
                  }}
                  className={cn(SELECT_SM, "min-w-[180px]")}
                >
                  <option value="keep">
                    {fillCopy(copy.pause.until, { time: end })}
                  </option>
                  {PAUSE_PRESET_MINUTES.map((minutes) => (
                    <option key={minutes} value={minutes}>
                      {copy.pause.presets[String(minutes) as "60"]}
                    </option>
                  ))}
                </select>
              </div>
            </div>
          ) : null}
        </div>
        <div className="flex shrink-0 items-center gap-2 pt-0.5">
          <span
            aria-hidden="true"
            className="text-crumb font-medium text-meta-foreground"
          >
            {on ? copy.quietHours.on : copy.quietHours.off}
          </span>
          <Toggle
            checked={on}
            disabled={saving}
            aria-labelledby={`${id}-t`}
            aria-describedby={`${id}-d`}
            onChange={(next) =>
              onChange(next ? from(PAUSE_PRESET_MINUTES[0]) : null)
            }
          />
        </div>
      </div>
    </div>
  );
}

function Ready({
  copy,
  initial,
  personName,
  timezoneLabel,
  save,
  onSave,
}: {
  copy: AccountNotificationsCopy;
  initial: AccountNotificationValues;
  personName: string;
  timezoneLabel: string;
  save: AccountSaveStatus;
  onSave: (values: AccountNotificationValues) => void;
}) {
  const [values, setValues] = React.useState(initial);
  React.useEffect(() => setValues(initial), [initial]);
  const saving = save.state === "saving";
  return (
    <>
      <p className="m-0 text-crumb leading-[1.55] text-muted-foreground">
        {copy.workspaceScope}
      </p>
      <Matrix
        copy={copy}
        values={values}
        personName={personName}
        saving={saving}
        onChange={(event, channel, next) =>
          setValues((current) => ({
            ...current,
            rows: {
              ...current.rows,
              [event]: { ...current.rows[event], [channel]: next },
            },
          }))
        }
      />
      <QuietHours
        copy={copy}
        value={values.quietHours}
        timezoneLabel={timezoneLabel}
        saving={saving}
        onChange={(quietHours) =>
          setValues((current) => ({ ...current, quietHours }))
        }
      />
      <Pause
        copy={copy}
        until={values.pausedUntil}
        saving={saving}
        onChange={(pausedUntil) =>
          setValues((current) => ({ ...current, pausedUntil }))
        }
      />
      {save.state === "error" || save.state === "conflict" ? (
        <p
          role="alert"
          className="m-0 rounded-md bg-danger-subtle px-3 py-2 text-metadata text-danger-subtle-foreground"
        >
          {save.state === "conflict" ? copy.saveConflict : copy.saveError}
        </p>
      ) : null}
      <div className="flex items-center gap-2.5">
        <Note className="flex-1">{copy.mentionRule}</Note>
        <button
          type="button"
          disabled={saving}
          onClick={() => onSave(values)}
          className={cn(BTN_PRIMARY, FOCUS)}
        >
          {saving ? copy.saving : copy.save}
        </button>
      </div>
      {save.state === "saved" ? <Toast>{copy.saved}</Toast> : null}
    </>
  );
}

/**
 * Account notifications (Final-Account `thong-bao`): the matrix of events by
 * channel (in the app, email), the same in every workspace, the daily quiet
 * hours, the pause, and the save. The
 * container owns the write and reports it through `save`.
 */
export function AccountNotificationsSurface({
  copy,
  preferences,
  save,
  onSave,
  onRetry,
}: AccountNotificationsSurfaceProps) {
  const titleId = React.useId();
  return (
    <section aria-labelledby={titleId} className="flex min-w-0 flex-col gap-4">
      <PageHead
        id={titleId}
        title={copy.title}
        description={copy.description}
      />
      {preferences.status === "loading" ? (
        <div
          role="status"
          aria-label={copy.loading}
          className="flex flex-col gap-3"
        >
          <Skeleton className="h-[330px] w-full rounded-[12px]" />
        </div>
      ) : preferences.status === "error" ? (
        <LoadError
          message={copy.loadError}
          retry={copy.retry}
          onRetry={onRetry}
        />
      ) : (
        <Ready
          copy={copy}
          initial={preferences.values}
          personName={preferences.personName}
          timezoneLabel={preferences.timezoneLabel}
          save={save}
          onSave={onSave}
        />
      )}
    </section>
  );
}

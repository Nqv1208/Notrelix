import { useId } from "react";
import {
  isScheduleTime,
  nextScheduleRun,
  type AutomationScheduleInput,
} from "@notrelix/work-management-core";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
  cn,
} from "@notrelix/ui-web";
import { dayMonthOf, timeOf, weekdayOf } from "./automation-format";
import { fillCopy } from "./board-settings-format";
import { INPUT_CLASS } from "./board-settings-parts";
import type { WorkspaceRulesCopy } from "./workspace-rules.copy";

const DAY_KEYS = ["mon", "tue", "wed", "thu", "fri", "sat", "sun"] as const;
// 0 = Sunday .. 6 = Saturday, as `weekdayOf` counts them.
const WEEKDAY_KEYS = ["sun", ...DAY_KEYS.slice(0, 6)] as const;

/** The zones the select lists: the two named ones first, then every zone the runtime knows, and the saved one. */
function zoneChoices(current: string): readonly string[] {
  const known =
    typeof Intl.supportedValuesOf === "function"
      ? Intl.supportedValuesOf("timeZone")
      : [];
  // The runtime lists Hanoi under its old name; the server's zone database knows both, and people look for Hanoi.
  const listed = known.filter((zone) => zone !== "Asia/Saigon");
  return [
    ...new Set([
      "Asia/Ho_Chi_Minh",
      "Asia/Singapore",
      ...listed,
      "UTC",
      current,
    ]),
  ];
}

/** "Monday 14/12 09:00 (Asia/Ho_Chi_Minh)": the next run in the schedule's own zone. */
export function nextRunText(
  schedule: AutomationScheduleInput,
  copy: WorkspaceRulesCopy,
  now: Date,
): string | null {
  const next = nextScheduleRun(schedule, now);
  if (!next) return null;
  const iso = next.toISOString();
  const zone = schedule.timeZone;
  const day = copy.form.schedule.dayLong[WEEKDAY_KEYS[weekdayOf(iso, zone)]!];
  return `${day} ${dayMonthOf(iso, zone)} ${timeOf(iso, zone)} (${zone})`;
}

/** "it is 09:00 every day (Asia/Ho_Chi_Minh)": the trigger of a schedule rule, in the words of the copy. */
export function scheduleSentence(
  schedule: AutomationScheduleInput,
  copy: WorkspaceRulesCopy,
): string {
  const values = { time: schedule.time, zone: schedule.timeZone };
  if (schedule.repeat === "daily")
    return fillCopy(copy.triggerScheduleDaily, values);
  const short = copy.form.schedule.dayShort;
  const days = [...schedule.days]
    .sort((a, b) => a - b)
    .map((day) => short[DAY_KEYS[day - 1]!])
    .join(", ");
  return fillCopy(copy.triggerScheduleWeekly, { ...values, days });
}

/**
 * The schedule of a rule that runs on a clock: time, zone, repeat, days, what a missed run does, and the next run.
 * It grows in place under the trigger choice; nothing above it moves.
 */
export function WorkspaceRuleSchedule({
  schedule,
  copy,
  now,
  error,
  onChange,
}: {
  schedule: AutomationScheduleInput;
  copy: WorkspaceRulesCopy;
  /** The clock the preview counts from; a story or a test fixes it. */
  now: Date;
  /** What the server refused about the schedule, said inside the group. */
  error?: string;
  onChange: (next: AutomationScheduleInput) => void;
}) {
  const t = copy.form.schedule;
  const id = useId();
  const timeValid = isScheduleTime(schedule.time);
  const next = nextRunText(schedule, copy, now);
  const row =
    "grid grid-cols-1 gap-1.5 sm:grid-cols-[132px_minmax(0,1fr)] sm:items-start sm:gap-2.5";
  const label = "pt-1.5 text-crumb font-semibold text-muted-foreground";
  const toggle = (on: boolean) =>
    cn(
      "h-7 min-w-[34px] cursor-pointer rounded-[7px] border border-line-strong bg-popover px-1 text-crumb font-semibold text-muted-foreground outline-none focus-visible:ring-2 focus-visible:ring-focus-ring",
      on && "border-transparent bg-brand-subtle text-brand-subtle-foreground",
    );
  return (
    <div
      role="group"
      aria-label={t.group}
      className="flex flex-col gap-2.5 rounded-[9px] border border-line bg-background px-3 py-2.5"
    >
      <div className={row}>
        <label className={label} htmlFor={`${id}-time`}>
          {t.time}
        </label>
        <div className="flex flex-col gap-1">
          <span className="flex flex-wrap items-center gap-2">
            <input
              id={`${id}-time`}
              type="text"
              inputMode="numeric"
              maxLength={5}
              value={schedule.time}
              aria-invalid={timeValid ? undefined : true}
              aria-describedby={timeValid ? undefined : `${id}-time-error`}
              onChange={(event) =>
                onChange({ ...schedule, time: event.target.value })
              }
              className={cn(INPUT_CLASS, "h-8 w-[84px] font-mono")}
            />
            <label className="sr-only" htmlFor={`${id}-zone`}>
              {t.zone}
            </label>
            <Select
              value={schedule.timeZone}
              onValueChange={(timeZone) => onChange({ ...schedule, timeZone })}
            >
              <SelectTrigger id={`${id}-zone`} className="h-8 w-[220px]">
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                {zoneChoices(schedule.timeZone).map((zone) => (
                  <SelectItem key={zone} value={zone}>
                    {t.zoneNames[zone] ?? zone}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          </span>
          {timeValid ? (
            <span className="text-item-note leading-[1.45] text-meta-foreground">
              {t.seasons}
            </span>
          ) : (
            <span
              id={`${id}-time-error`}
              role="alert"
              className="text-crumb text-danger-text"
            >
              {t.timeInvalid}
            </span>
          )}
        </div>
      </div>
      <div className={row}>
        <span id={`${id}-repeat`} className={label}>
          {t.repeat}
        </span>
        <div
          role="group"
          aria-labelledby={`${id}-repeat`}
          className="flex flex-col gap-2"
        >
          <div className="inline-flex gap-0.5 self-start rounded-lg border border-line-strong bg-popover p-0.5">
            {(["daily", "weekly"] as const).map((repeat) => (
              <button
                key={repeat}
                type="button"
                aria-pressed={schedule.repeat === repeat}
                onClick={() => onChange({ ...schedule, repeat })}
                className={cn(
                  "h-[26px] cursor-pointer rounded-[6px] border-0 bg-transparent px-2.5 text-crumb font-medium whitespace-nowrap text-muted-foreground outline-none focus-visible:ring-2 focus-visible:ring-focus-ring",
                  schedule.repeat === repeat &&
                    "bg-brand-subtle font-semibold text-brand-subtle-foreground",
                )}
              >
                {t[repeat]}
              </button>
            ))}
          </div>
          {schedule.repeat === "weekly" ? (
            <div className="flex flex-col gap-1">
              <div
                role="group"
                aria-label={t.days}
                className="flex flex-wrap gap-1"
              >
                {DAY_KEYS.map((key, index) => {
                  const day = index + 1;
                  const on = schedule.days.includes(day);
                  return (
                    <button
                      key={key}
                      type="button"
                      aria-pressed={on}
                      aria-label={t.dayLong[key]}
                      onClick={() =>
                        onChange({
                          ...schedule,
                          days: on
                            ? schedule.days.filter((d) => d !== day)
                            : [...schedule.days, day].sort((a, b) => a - b),
                        })
                      }
                      className={toggle(on)}
                    >
                      {t.dayShort[key]}
                    </button>
                  );
                })}
              </div>
              {schedule.days.length === 0 ? (
                <span role="alert" className="text-crumb text-danger-text">
                  {t.daysNone}
                </span>
              ) : null}
            </div>
          ) : null}
        </div>
      </div>
      <div className={row}>
        <span id={`${id}-missed`} className={label}>
          {t.missed}
        </span>
        <div
          role="radiogroup"
          aria-labelledby={`${id}-missed`}
          className="flex flex-col gap-1.5"
        >
          {(["catch-up", "skip"] as const).map((missed) => (
            <label
              key={missed}
              className="flex cursor-pointer items-start gap-2 text-item-small"
            >
              <input
                type="radio"
                name={`${id}-missed`}
                checked={schedule.missed === missed}
                onChange={() => onChange({ ...schedule, missed })}
                className="mt-[3px] mr-0 ml-0 accent-primary"
              />
              <span>
                {missed === "catch-up" ? t.catchUp : t.skip}
                <small className="block text-item-note text-meta-foreground">
                  {missed === "catch-up" ? t.catchUpHint : t.skipHint}
                </small>
              </span>
            </label>
          ))}
        </div>
      </div>
      {error ? (
        <p role="alert" className="m-0 text-crumb text-danger-text">
          {error}
        </p>
      ) : null}
      <p
        role="status"
        data-testid="schedule-next-run"
        className="m-0 rounded-lg border border-line bg-popover px-2.5 py-2 text-item-small"
      >
        {next ? (
          fillCopy(t.nextRun, { when: next })
        ) : (
          <span className="text-meta-foreground">{t.nextRunNone}</span>
        )}
      </p>
    </div>
  );
}

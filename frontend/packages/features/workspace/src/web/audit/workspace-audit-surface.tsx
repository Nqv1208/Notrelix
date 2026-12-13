import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
  Skeleton,
  cn,
} from "@notrelix/ui-web";
import { formatCopy } from "../shell/shell-models";
import { FOCUS } from "../spaces/space-page-parts";
import type { WorkspaceTeamsCopy } from "../teams/workspace-teams.copy";
import {
  WorkspaceSetupFrame,
  type SetupFrameProps,
} from "../teams/workspace-setup-frame";
import {
  humanizeAuditAction,
  isAuditFiltered,
  type AuditActorOption,
  type AuditExportState,
  type AuditFilterState,
  type AuditOutcomeFilter,
  type AuditPeriod,
  type AuditState,
  type AuditViewRow,
} from "./workspace-audit-models";
import type { WorkspaceAuditCopy } from "./workspace-audit.copy";

export interface WorkspaceAuditSurfaceProps {
  readonly copy: WorkspaceAuditCopy;
  readonly teamsCopy: WorkspaceTeamsCopy;
  readonly frame: SetupFrameProps;
  readonly state: AuditState;
  readonly filter: AuditFilterState;
  readonly actors: readonly AuditActorOption[];
  /** True for the workspace Owner; an Admin sees the button inert with the reason. */
  readonly canExport: boolean;
  readonly exportState: AuditExportState;
  readonly onFilter: (next: AuditFilterState) => void;
  readonly onMore: () => void;
  readonly onRetry: () => void;
  readonly onExport: () => void;
}

const BUTTON =
  "inline-flex h-8 items-center rounded-[7px] border border-line-strong bg-popover px-3 text-crumb font-medium text-foreground hover:bg-state-hover-strong disabled:cursor-not-allowed disabled:opacity-60 dark:bg-card";

const PERIODS: readonly AuditPeriod[] = ["all", "7d", "30d", "90d"];
const OUTCOMES: readonly AuditOutcomeFilter[] = ["all", "Succeeded", "Denied"];
const ALL = "__all";

function Notice({
  role,
  children,
}: {
  role: "alert" | "status";
  children: React.ReactNode;
}) {
  return (
    <div
      role={role}
      className="flex flex-wrap items-center justify-between gap-3 rounded-[12px] border border-line bg-popover px-4 py-3 dark:bg-card"
    >
      {children}
    </div>
  );
}

function OutcomeTag({
  row,
  copy,
}: {
  row: AuditViewRow;
  copy: WorkspaceAuditCopy;
}) {
  const label =
    row.outcome === "succeeded"
      ? copy.table.outcome.succeeded
      : row.outcome === "denied"
        ? copy.table.outcome.denied
        : row.outcomeText;
  return (
    <span
      className={cn(
        "inline-flex h-5 items-center rounded-[5px] px-[7px] text-micro font-semibold whitespace-nowrap",
        row.outcome === "denied"
          ? "bg-danger-subtle text-danger-text"
          : "bg-state-hover-strong text-muted-foreground",
      )}
    >
      {label}
    </span>
  );
}

function FilterSelect({
  label,
  value,
  onChange,
  options,
}: {
  label: string;
  value: string;
  onChange: (value: string) => void;
  options: readonly { value: string; label: string }[];
}) {
  return (
    <label className="flex flex-col gap-1 text-xs font-medium text-meta-foreground">
      {label}
      <Select value={value} onValueChange={onChange}>
        <SelectTrigger size="sm" aria-label={label} className="min-w-[160px]">
          <SelectValue />
        </SelectTrigger>
        <SelectContent>
          {options.map((option) => (
            <SelectItem key={option.value} value={option.value}>
              {option.label}
            </SelectItem>
          ))}
        </SelectContent>
      </Select>
    </label>
  );
}

/**
 * Audit log of the workspace (UC-GOV-H02, H03): the rows newest first, three filters, paging by "Show more" and the
 * Owner's CSV export. Read-only: no row has an edit or delete control.
 */
export function WorkspaceAuditSurface(props: WorkspaceAuditSurfaceProps) {
  const { copy, state, filter } = props;
  const filtered = isAuditFiltered(filter);
  const forbidden = state.status === "error" && state.reason === "forbidden";
  const exportNote =
    props.exportState === "failed"
      ? copy.export.failed
      : props.exportState === "too-large"
        ? copy.export.tooLarge
        : props.exportState === "forbidden"
          ? copy.export.forbidden
          : null;

  return (
    <WorkspaceSetupFrame copy={props.teamsCopy} frame={props.frame}>
      <section aria-labelledby="audit-title" className="flex flex-col gap-4">
        <div data-f="ph" className="flex flex-wrap items-start gap-3">
          <div className="min-w-0 flex-1">
            <h2
              id="audit-title"
              className="m-0 text-lg leading-[1.45] font-[650] text-foreground"
            >
              {copy.title}
            </h2>
            <p className="m-0 mt-[3px] max-w-[66ch] text-compact leading-normal text-meta-foreground">
              {formatCopy(copy.description, {
                workspace: props.frame.workspaceName,
              })}
            </p>
          </div>
          {forbidden ? null : (
            <div className="flex flex-col items-end gap-1">
              <button
                type="button"
                data-f="audit-export"
                className={cn(BUTTON, FOCUS)}
                disabled={
                  !props.canExport ||
                  props.exportState === "pending" ||
                  state.status !== "ready"
                }
                title={props.canExport ? undefined : copy.export.ownerOnly}
                onClick={props.onExport}
              >
                {props.exportState === "pending"
                  ? copy.export.pending
                  : copy.export.action}
              </button>
              {props.canExport ? null : (
                <span className="text-xs text-meta-foreground">
                  {copy.export.ownerOnly}
                </span>
              )}
            </div>
          )}
        </div>

        {exportNote ? (
          <p
            role="alert"
            data-f="audit-export-note"
            className="m-0 max-w-[66ch] text-crumb text-danger-text"
          >
            {exportNote}
          </p>
        ) : props.canExport && !forbidden ? (
          <p className="m-0 max-w-[66ch] text-xs text-meta-foreground">
            {copy.export.note}
          </p>
        ) : null}

        {forbidden ? (
          <div
            role="alert"
            data-f="audit-forbidden"
            className="rounded-[12px] border border-line bg-popover px-5 py-6 dark:bg-card"
          >
            <b className="block text-body font-semibold text-foreground">
              {copy.forbidden.title}
            </b>
            <p className="m-0 mt-1 max-w-[60ch] text-crumb leading-[1.55] text-muted-foreground">
              {copy.forbidden.text}
            </p>
          </div>
        ) : (
          <>
            <div
              role="group"
              aria-label={copy.filters.label}
              data-f="audit-filters"
              className="flex flex-wrap items-end gap-3"
            >
              <FilterSelect
                label={copy.filters.actor}
                value={filter.actor === "" ? ALL : filter.actor}
                onChange={(value) =>
                  props.onFilter({
                    ...filter,
                    actor: value === ALL ? "" : value,
                  })
                }
                options={[
                  { value: ALL, label: copy.filters.anyone },
                  ...props.actors.map((actor) => ({
                    value: actor.userId,
                    label: actor.name,
                  })),
                ]}
              />
              <FilterSelect
                label={copy.filters.outcome}
                value={filter.outcome}
                onChange={(value) =>
                  props.onFilter({
                    ...filter,
                    outcome: value as AuditOutcomeFilter,
                  })
                }
                options={OUTCOMES.map((value) => ({
                  value,
                  label: copy.filters.outcomes[value],
                }))}
              />
              <FilterSelect
                label={copy.filters.period}
                value={filter.period}
                onChange={(value) =>
                  props.onFilter({ ...filter, period: value as AuditPeriod })
                }
                options={PERIODS.map((value) => ({
                  value,
                  label: copy.filters.periods[value],
                }))}
              />
              {filtered ? (
                <button
                  type="button"
                  className={cn(BUTTON, FOCUS)}
                  onClick={() =>
                    props.onFilter({ actor: "", outcome: "all", period: "all" })
                  }
                >
                  {copy.filters.clear}
                </button>
              ) : null}
            </div>

            {state.status === "loading" ? (
              <div
                role="status"
                aria-label={copy.loading}
                className="flex flex-col gap-2"
              >
                <Skeleton className="h-10 w-full rounded-[8px]" />
                <Skeleton className="h-10 w-full rounded-[8px]" />
                <Skeleton className="h-10 w-full rounded-[8px]" />
              </div>
            ) : state.status === "error" ? (
              <Notice role="alert">
                <p className="m-0 text-body text-muted-foreground">
                  {copy.error}
                </p>
                <button
                  type="button"
                  onClick={props.onRetry}
                  className={cn(BUTTON, "h-7 px-2.5", FOCUS)}
                >
                  {copy.retry}
                </button>
              </Notice>
            ) : state.data.rows.length === 0 ? (
              <div
                data-f="audit-empty"
                className="rounded-[12px] border border-dashed border-line-strong px-5 py-8 text-center"
              >
                <b className="block text-body font-semibold text-foreground">
                  {filtered ? copy.noMatch.title : copy.empty.title}
                </b>
                <p className="m-0 mt-1 text-crumb text-muted-foreground">
                  {filtered ? copy.noMatch.text : copy.empty.text}
                </p>
              </div>
            ) : (
              <>
                <div className="overflow-x-auto rounded-[12px] border border-line bg-popover dark:bg-card">
                  <table
                    data-f="audit-table"
                    aria-label={formatCopy(copy.table.label, {
                      workspace: props.frame.workspaceName,
                    })}
                    className="w-full border-collapse text-left text-compact"
                  >
                    <thead>
                      <tr className="border-b border-line text-xs font-semibold text-meta-foreground">
                        <th scope="col" className="px-4 py-2.5 font-semibold">
                          {copy.table.head.time}
                        </th>
                        <th scope="col" className="px-4 py-2.5 font-semibold">
                          {copy.table.head.actor}
                        </th>
                        <th scope="col" className="px-4 py-2.5 font-semibold">
                          {copy.table.head.action}
                        </th>
                        <th
                          scope="col"
                          className="px-4 py-2.5 font-semibold max-md:hidden"
                        >
                          {copy.table.head.target}
                        </th>
                        <th scope="col" className="px-4 py-2.5 font-semibold">
                          {copy.table.head.outcome}
                        </th>
                      </tr>
                    </thead>
                    <tbody>
                      {state.data.rows.map((row) => (
                        <tr
                          key={row.id}
                          data-f="audit-row"
                          className="border-b border-line last:border-b-0"
                        >
                          <td className="px-4 py-2.5 whitespace-nowrap text-muted-foreground tabular-nums">
                            {row.time}
                          </td>
                          <td className="px-4 py-2.5 text-foreground">
                            {row.actor}
                          </td>
                          <td className="px-4 py-2.5 text-foreground">
                            {copy.rule.actions[row.action] ??
                              humanizeAuditAction(row.action)}
                            {row.detail ? (
                              <span className="block text-crumb text-muted-foreground">
                                {row.detail}
                              </span>
                            ) : null}
                          </td>
                          <td className="px-4 py-2.5 text-muted-foreground max-md:hidden">
                            {row.target ?? ""}
                          </td>
                          <td className="px-4 py-2.5">
                            <OutcomeTag row={row} copy={copy} />
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
                <div className="flex flex-wrap items-center gap-3">
                  <span role="status" className="text-xs text-meta-foreground">
                    {formatCopy(
                      state.data.rows.length === 1
                        ? copy.table.count_one
                        : copy.table.count_other,
                      { count: state.data.rows.length },
                    )}
                  </span>
                  {state.data.hasMore ? (
                    <button
                      type="button"
                      data-f="audit-more"
                      disabled={state.data.isFetchingMore}
                      onClick={props.onMore}
                      className={cn(BUTTON, FOCUS)}
                    >
                      {state.data.isFetchingMore ? copy.moreLoading : copy.more}
                    </button>
                  ) : null}
                  {state.data.isMoreError ? (
                    <span role="alert" className="text-crumb text-danger-text">
                      {copy.moreFailed}
                    </span>
                  ) : null}
                </div>
              </>
            )}
          </>
        )}
      </section>
    </WorkspaceSetupFrame>
  );
}

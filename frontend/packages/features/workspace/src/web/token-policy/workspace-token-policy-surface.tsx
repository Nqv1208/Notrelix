import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
  Skeleton,
  cn,
} from "@notrelix/ui-web";
import type { SectionState } from "../home/home-models";
import { formatCopy } from "../shell/shell-models";
import { FOCUS } from "../spaces/space-page-parts";
import type { WorkspaceTeamsCopy } from "../teams/workspace-teams.copy";
import {
  WorkspaceSetupFrame,
  type SetupFrameProps,
} from "../teams/workspace-setup-frame";
import type { WorkspaceTokenPolicyCopy } from "./workspace-token-policy.copy";

export interface TokenPolicyView {
  /** The workspace's own cap in days; `null` = only the platform maximum. */
  readonly capDays: number | null;
}

export type TokenPolicyFailure = "conflict" | "forbidden" | "failed" | null;

export interface WorkspaceTokenPolicySurfaceProps {
  readonly copy: WorkspaceTokenPolicyCopy;
  readonly teamsCopy: WorkspaceTeamsCopy;
  readonly frame: SetupFrameProps;
  readonly state: SectionState<TokenPolicyView>;
  /** True for the workspace Owner; an Admin sees the page read-only with the reason. */
  readonly canManage: boolean;
  readonly saving: boolean;
  /** A write that was accepted, until the next change. */
  readonly saved: boolean;
  readonly failure: TokenPolicyFailure;
  /** Where issuing and revoking live; `null` hides the link. */
  readonly tokensLink: { href: string; onNavigate: () => void } | null;
  readonly onChange: (capDays: number | null) => void;
  readonly onRetry: () => void;
}

const NONE = "none";
const KEYS = ["none", "d30", "d90", "d180", "d365"] as const;
type Key = (typeof KEYS)[number];

const keyOf = (days: number | null): Key =>
  days === 30
    ? "d30"
    : days === 90
      ? "d90"
      : days === 180
        ? "d180"
        : days === 365
          ? "d365"
          : NONE;
const daysOf = (key: Key): number | null =>
  key === "d30"
    ? 30
    : key === "d90"
      ? 90
      : key === "d180"
        ? 180
        : key === "d365"
          ? 365
          : null;

/** API tokens of the workspace (UC-GOV-H08): the Owner's cap on how long a new token may last. */
export function WorkspaceTokenPolicySurface(
  props: WorkspaceTokenPolicySurfaceProps,
) {
  const { copy, state } = props;
  const failure = props.failure === null ? null : copy.failures[props.failure];
  return (
    <WorkspaceSetupFrame copy={props.teamsCopy} frame={props.frame}>
      <section
        aria-labelledby="token-policy-title"
        className="flex flex-col gap-4"
      >
        <div data-f="ph">
          <h2
            id="token-policy-title"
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
        {state.status === "loading" ? (
          <div
            role="status"
            aria-label={copy.loading}
            className="flex flex-col gap-2"
          >
            <Skeleton className="h-24 w-full rounded-[12px]" />
            <Skeleton className="h-16 w-full rounded-[12px]" />
          </div>
        ) : state.status === "error" ? (
          <div
            role="alert"
            className="flex flex-wrap items-center justify-between gap-3 rounded-[12px] border border-line bg-popover px-4 py-3 dark:bg-card"
          >
            <p className="m-0 text-body text-muted-foreground">{copy.error}</p>
            <button
              type="button"
              onClick={props.onRetry}
              className={cn(
                "inline-flex h-7 items-center rounded-[7px] border border-line-strong bg-popover px-2.5 text-crumb font-medium hover:bg-state-hover-strong dark:bg-card",
                FOCUS,
              )}
            >
              {copy.retry}
            </button>
          </div>
        ) : (
          <div
            data-f="set"
            className="rounded-[12px] border border-line bg-popover dark:bg-card"
          >
            <div className="flex items-start gap-[18px] px-[18px] py-4">
              <div className="min-w-0 flex-1">
                <label
                  htmlFor="token-cap"
                  className="block text-body leading-[1.45] font-semibold text-foreground"
                >
                  {copy.cap.title}
                </label>
                <p className="m-0 mt-1 max-w-[64ch] text-crumb leading-[1.55] text-muted-foreground">
                  {copy.cap.text}
                </p>
                {props.canManage ? null : (
                  <span className="mt-1.5 block text-xs text-meta-foreground">
                    {copy.cap.ownerOnly}
                  </span>
                )}
                {failure ? (
                  <p
                    role="alert"
                    className="m-0 mt-2 text-crumb text-danger-text"
                  >
                    {failure}
                  </p>
                ) : props.saved ? (
                  <p
                    role="status"
                    className="m-0 mt-2 text-crumb text-meta-foreground"
                  >
                    {copy.cap.saved}
                  </p>
                ) : null}
              </div>
              <div className="flex shrink-0 items-center gap-2 pt-0.5">
                {props.saving ? (
                  <span className="text-crumb text-meta-foreground">
                    {copy.cap.saving}
                  </span>
                ) : null}
                <Select
                  value={keyOf(state.data.capDays)}
                  disabled={!props.canManage || props.saving}
                  onValueChange={(value) =>
                    props.onChange(daysOf(value as Key))
                  }
                >
                  <SelectTrigger
                    id="token-cap"
                    size="sm"
                    aria-label={copy.cap.label}
                    title={props.canManage ? undefined : copy.cap.ownerOnly}
                    className="min-w-[210px]"
                  >
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    {KEYS.map((key) => (
                      <SelectItem key={key} value={key}>
                        {copy.cap.options[key]}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              </div>
            </div>
            <div className="flex items-start gap-[18px] border-t border-line px-[18px] py-4">
              <div className="min-w-0 flex-1">
                <b className="block text-body leading-[1.45] font-semibold text-foreground">
                  {copy.manage.title}
                </b>
                <p className="m-0 mt-1 max-w-[64ch] text-crumb leading-[1.55] text-muted-foreground">
                  {props.canManage ? copy.manage.text : copy.manage.ownerOnly}
                </p>
              </div>
              {props.canManage && props.tokensLink ? (
                <a
                  href={props.tokensLink.href}
                  onClick={(event) => {
                    if (
                      event.metaKey ||
                      event.ctrlKey ||
                      event.shiftKey ||
                      event.button !== 0
                    )
                      return;
                    event.preventDefault();
                    props.tokensLink?.onNavigate();
                  }}
                  className={cn(
                    "inline-flex h-8 shrink-0 items-center rounded-[7px] border border-line-strong bg-popover px-3 text-crumb font-medium text-foreground hover:bg-state-hover-strong dark:bg-card",
                    FOCUS,
                  )}
                >
                  {copy.manage.open}
                </a>
              ) : null}
            </div>
          </div>
        )}
      </section>
    </WorkspaceSetupFrame>
  );
}

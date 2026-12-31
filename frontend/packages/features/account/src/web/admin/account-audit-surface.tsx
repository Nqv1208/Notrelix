import * as React from "react";
import {
  Building2,
  ChevronDown,
  FileText,
  List,
  Lock,
  RotateCw,
  Shield,
  TriangleAlert,
  CreditCard,
} from "lucide-react";
import {
  cn,
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuRadioGroup,
  DropdownMenuRadioItem,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
} from "@notrelix/ui-web";

import type {
  AccountAdminOverview,
  AccountAuditArea,
  AccountAuditEntry,
  AccountAuditWindow,
} from "../../core/types/account";
import { Avatar, BTN, FOCUS } from "../shared/account-parts";
import { fillCopy } from "../shared/account-surface-model";
import type { AccountAdminCopy } from "./account-admin.copy";
import {
  AccountAdminForbidden,
  AccountAdminFrame,
  type AccountAdminLinks,
  PANEL,
  Skeleton,
} from "./account-admin-frame";

export type AccountAuditState =
  | { readonly status: "loading" }
  | { readonly status: "error" }
  | { readonly status: "forbidden" }
  | {
      readonly status: "ready";
      readonly entries: readonly AccountAuditEntry[];
      readonly hasMore: boolean;
      readonly isFetchingMore: boolean;
      readonly isMoreError: boolean;
    };

export interface AccountAuditSurfaceProps {
  readonly copy: AccountAdminCopy;
  readonly state: AccountAuditState;
  readonly overview: AccountAdminOverview | null;
  readonly links: AccountAdminLinks;
  readonly area: AccountAuditArea;
  readonly window: AccountAuditWindow;
  readonly formatTime: (iso: string) => string;
  readonly onArea: (area: AccountAuditArea) => void;
  readonly onWindow: (window: AccountAuditWindow) => void;
  readonly onMore: () => void;
  readonly onRetry: () => void;
  readonly onHome: () => void;
  readonly onNavigate: (href: string) => void;
}

const AREAS: readonly AccountAuditArea[] = [
  "all",
  "account",
  "security",
  "roles",
  "billing",
];
const WINDOWS: readonly AccountAuditWindow[] = ["7d", "30d", "90d", "all"];
const AREA_ICONS: Record<AccountAuditArea, React.ReactNode> = {
  all: <List aria-hidden="true" />,
  account: <Building2 aria-hidden="true" />,
  security: <Lock aria-hidden="true" />,
  roles: <Shield aria-hidden="true" />,
  billing: <CreditCard aria-hidden="true" />,
};
const TAGS: Record<Exclude<AccountAuditArea, "all">, string> = {
  account: "bg-state-hover text-muted-foreground",
  security: "bg-warning-subtle text-warning-text",
  roles: "bg-brand-subtle text-link",
  billing: "bg-state-hover text-foreground",
};
const ROW =
  "grid grid-cols-[112px_220px_minmax(0,1fr)] items-center gap-4 px-4 max-md:grid-cols-1 max-md:gap-1.5";
const MENU_ITEM =
  "flex items-start gap-2.5 rounded-[8px] py-2 pr-8 pl-2.5 text-nav data-[state=checked]:bg-brand-subtle [&>svg]:mt-0.5 [&>svg]:text-muted-foreground";

function fill(
  template: string,
  values: Record<string, React.ReactNode>,
): React.ReactNode[] {
  return template
    .split(/(\{\{\w+\}\})/)
    .filter((part) => part !== "")
    .map((part, index) => {
      const key = /^\{\{(\w+)\}\}$/.exec(part)?.[1];
      return key && key in values ? (
        <React.Fragment key={`v${index}`}>{values[key]}</React.Fragment>
      ) : (
        <React.Fragment key={`t${index}`}>{part}</React.Fragment>
      );
    });
}

function describe(
  copy: AccountAdminCopy,
  entry: AccountAuditEntry,
  workspaceName: (id: string) => string,
): {
  area: Exclude<AccountAuditArea, "all">;
  title: React.ReactNode[];
  detail: string | null;
} {
  const audit = copy.audit;
  if (entry.source === "role")
    return {
      area: "roles",
      title: fill(audit.changes[entry.kind], {
        role: <b className="font-semibold">{entry.roleName}</b>,
        person: entry.subjectName ?? copy.activity.aPerson,
      }),
      detail: entry.workspaceId
        ? fillCopy(audit.inWorkspace, {
            workspace: workspaceName(entry.workspaceId),
          })
        : null,
    };
  const isSwitch =
    entry.kind === "MfaRequirementChanged" ||
    entry.kind === "SsoRequirementChanged";
  return {
    area: entry.kind.startsWith("Billing")
      ? "billing"
      : entry.kind === "AccountRenamed" ||
          entry.kind === "AccountLegalNameChanged"
        ? "account"
        : "security",
    title: fill(audit.changes[entry.kind], {
      state: (
        <b className="font-semibold">
          {entry.summary === "On" ? audit.on : audit.off}
        </b>
      ),
    }),
    detail: isSwitch || entry.summary === "" ? null : entry.summary,
  };
}

export function AccountAuditSurface({
  copy,
  state,
  overview,
  links,
  area,
  window,
  formatTime,
  onArea,
  onWindow,
  onMore,
  onRetry,
  onHome,
  onNavigate,
}: AccountAuditSurfaceProps) {
  if (state.status === "forbidden")
    return <AccountAdminForbidden copy={copy} onHome={onHome} />;

  const audit = copy.audit;
  const filtered = area !== "all" || window !== "all";
  const workspaceName = (id: string) =>
    overview?.workspaces.find((w) => w.id === id)?.name ??
    copy.activity.aWorkspace;
  const lead = overview
    ? fillCopy(audit.lead, { account: overview.account.name })
    : audit.leadPlain;

  const header = (
    <div
      className={cn(
        ROW,
        "h-9 rounded-t-[12px] border-b border-line bg-background text-xs font-semibold text-meta-foreground max-md:hidden",
      )}
    >
      <span>{audit.columns.time}</span>
      <span>{audit.columns.actor}</span>
      <span>{audit.columns.change}</span>
    </div>
  );

  return (
    <AccountAdminFrame
      copy={copy}
      section="audit"
      overview={overview}
      accountName={overview?.account.name ?? null}
      links={links}
      onNavigate={onNavigate}
    >
      <div>
        <h2 className="m-0 text-section-heading font-[650]">{audit.title}</h2>
        <p className="mt-[3px] mb-0 max-w-[66ch] text-compact leading-[1.5] text-meta-foreground">
          {lead}
          {state.status === "loading" ? (
            <>
              <br />
              <span role="status">{audit.loading}</span>
            </>
          ) : null}
        </p>
      </div>

      <div
        role="group"
        aria-label={audit.filters}
        className="flex flex-wrap items-center gap-2.5"
      >
        <DropdownMenu>
          <DropdownMenuTrigger asChild disabled={state.status === "loading"}>
            <button
              type="button"
              className={cn(
                BTN,
                "aria-expanded:border-primary aria-expanded:ring-2 aria-expanded:ring-brand-subtle [&_svg]:size-3.5",
                area !== "all" &&
                  "border-primary bg-brand-subtle text-link dark:bg-brand-subtle",
                FOCUS,
              )}
            >
              <span
                className={
                  area !== "all"
                    ? "text-link"
                    : "font-normal text-meta-foreground"
                }
              >
                {audit.area}
              </span>
              {audit.areas[area]}
              <ChevronDown
                aria-hidden="true"
                className="text-meta-foreground"
              />
            </button>
          </DropdownMenuTrigger>
          <DropdownMenuContent
            align="start"
            aria-label={audit.areaMenu}
            className="w-[340px] rounded-[12px] border-line-strong p-1.5"
          >
            <DropdownMenuRadioGroup
              value={area}
              onValueChange={(next) => {
                const option = AREAS.find((o) => o === next);
                if (option) onArea(option);
              }}
            >
              {AREAS.map((option) => (
                <React.Fragment key={option}>
                  <DropdownMenuRadioItem value={option} className={MENU_ITEM}>
                    {AREA_ICONS[option]}
                    <span className="min-w-0 flex-1">
                      <b className="block font-semibold">
                        {audit.areas[option]}
                      </b>
                      <small className="block text-xs leading-[1.4] text-meta-foreground">
                        {audit.areaHints[option]}
                      </small>
                    </span>
                  </DropdownMenuRadioItem>
                  {option === "all" ? <DropdownMenuSeparator /> : null}
                </React.Fragment>
              ))}
            </DropdownMenuRadioGroup>
          </DropdownMenuContent>
        </DropdownMenu>

        <DropdownMenu>
          <DropdownMenuTrigger asChild disabled={state.status === "loading"}>
            <button
              type="button"
              className={cn(
                BTN,
                "aria-expanded:border-primary aria-expanded:ring-2 aria-expanded:ring-brand-subtle [&_svg]:size-3.5",
                window !== "all" &&
                  "border-primary bg-brand-subtle text-link dark:bg-brand-subtle",
                FOCUS,
              )}
            >
              <span
                className={
                  window !== "all"
                    ? "text-link"
                    : "font-normal text-meta-foreground"
                }
              >
                {audit.time}
              </span>
              {audit.windows[window]}
              <ChevronDown
                aria-hidden="true"
                className="text-meta-foreground"
              />
            </button>
          </DropdownMenuTrigger>
          <DropdownMenuContent
            align="start"
            aria-label={audit.timeMenu}
            className="w-[200px] rounded-[12px] border-line-strong p-1.5"
          >
            <DropdownMenuRadioGroup
              value={window}
              onValueChange={(next) => {
                const option = WINDOWS.find((o) => o === next);
                if (option) onWindow(option);
              }}
            >
              {WINDOWS.map((option) => (
                <DropdownMenuRadioItem
                  key={option}
                  value={option}
                  className={cn(MENU_ITEM, "font-semibold")}
                >
                  {audit.windows[option]}
                </DropdownMenuRadioItem>
              ))}
            </DropdownMenuRadioGroup>
          </DropdownMenuContent>
        </DropdownMenu>

        <span className="ml-auto text-crumb text-meta-foreground">
          {audit.newestFirst}
        </span>
      </div>

      {state.status === "error" ? (
        <div
          role="alert"
          className="flex items-center gap-2.5 rounded-[10px] bg-danger-subtle px-3.5 py-[11px] text-compact leading-[1.5] text-danger-text max-sm:flex-wrap [&>svg]:size-4 [&>svg]:flex-none"
        >
          <TriangleAlert aria-hidden="true" />
          <span className="min-w-0 flex-1">
            <b className="font-semibold text-foreground">{audit.errorTitle}</b>
            <br />
            {audit.errorBody}
          </span>
          <button
            type="button"
            onClick={onRetry}
            className={cn(BTN, FOCUS, "[&_svg]:size-[15px]")}
          >
            <RotateCw aria-hidden="true" />
            {audit.retry}
          </button>
        </div>
      ) : null}

      {state.status === "loading" ? (
        <div
          aria-busy="true"
          className={cn("rounded-[12px] border border-line", PANEL)}
        >
          {header}
          {[0, 1, 2, 3, 4, 5].map((i) => (
            <div
              key={i}
              className={cn(
                ROW,
                "min-h-[58px] py-[9px]",
                i > 0 && "border-t border-line",
              )}
            >
              <Skeleton className="h-3 w-[84px]" />
              <span className="flex items-center gap-[9px]">
                <Skeleton className="size-[22px] rounded-full" />
                <Skeleton className="h-3 w-[120px]" />
              </span>
              <span className="flex items-center gap-2.5">
                <Skeleton className="h-5 w-[62px] rounded-[5px]" />
                <Skeleton className="h-3 w-[55%]" />
              </span>
            </div>
          ))}
        </div>
      ) : null}

      {state.status === "ready" && state.entries.length === 0 ? (
        <div
          className={cn(
            "flex flex-col items-center gap-2 rounded-[12px] border border-dashed border-line-strong px-6 py-10 text-center",
            PANEL,
          )}
        >
          <span
            aria-hidden="true"
            className="grid size-11 place-items-center rounded-[12px] bg-state-hover text-muted-foreground [&_svg]:size-[22px]"
          >
            <FileText />
          </span>
          <b className="mt-1 text-body font-[650]">
            {filtered ? audit.emptyFilteredTitle : audit.emptyTitle}
          </b>
          <p className="m-0 mb-1.5 max-w-[52ch] text-compact leading-[1.5] text-meta-foreground">
            {filtered ? audit.emptyFilteredBody : audit.emptyBody}
          </p>
          {filtered ? (
            <button
              type="button"
              className={cn(BTN, FOCUS)}
              onClick={() => {
                onArea("all");
                onWindow("all");
              }}
            >
              {audit.clear}
            </button>
          ) : null}
        </div>
      ) : null}

      {state.status === "ready" && state.entries.length > 0 ? (
        <>
          <div className={cn("rounded-[12px] border border-line", PANEL)}>
            {header}
            <ul aria-label={audit.listLabel} className="m-0 list-none p-0">
              {state.entries.map((entry, index) => {
                const {
                  area: tag,
                  title,
                  detail,
                } = describe(copy, entry, workspaceName);
                return (
                  <li
                    key={`${entry.source}-${entry.id}`}
                    className={cn(
                      ROW,
                      "min-h-[58px] py-[9px]",
                      index > 0 && "border-t border-line",
                    )}
                  >
                    <time
                      dateTime={entry.occurredAt}
                      className="text-crumb whitespace-nowrap text-meta-foreground tabular-nums"
                    >
                      {formatTime(entry.occurredAt)}
                    </time>
                    {entry.actorName ? (
                      <span className="flex min-w-0 items-center gap-[9px] text-nav font-medium">
                        <Avatar
                          name={entry.actorName}
                          className="size-[22px] text-avatar-sm"
                        />
                        <span className="truncate">{entry.actorName}</span>
                      </span>
                    ) : (
                      <span className="flex min-w-0 items-center gap-[9px] text-nav text-meta-foreground">
                        <span
                          aria-hidden="true"
                          className="grid size-[22px] flex-none place-items-center rounded-full bg-state-hover text-avatar-sm font-bold text-muted-foreground"
                        >
                          ?
                        </span>
                        <span className="truncate">
                          {entry.source === "account" && entry.actorSource
                            ? audit.actorSources[entry.actorSource]
                            : audit.leftAccount}
                        </span>
                      </span>
                    )}
                    <span className="flex min-w-0 items-start gap-2.5 text-nav leading-[1.45]">
                      <span
                        className={cn(
                          "mt-px inline-flex h-5 w-20 flex-none items-center justify-center rounded-[5px] text-frame-cap font-semibold whitespace-nowrap",
                          TAGS[tag],
                        )}
                      >
                        {audit.areas[tag]}
                      </span>
                      <span className="min-w-0">
                        {title}
                        {detail ? (
                          <small className="block truncate text-xs text-meta-foreground">
                            {detail}
                          </small>
                        ) : null}
                      </span>
                    </span>
                  </li>
                );
              })}
            </ul>
          </div>
          {state.hasMore || state.isMoreError ? (
            <div className="flex items-center justify-center gap-3 text-crumb text-meta-foreground">
              {state.isMoreError ? (
                <span role="alert">{audit.moreError}</span>
              ) : null}
              <button
                type="button"
                className={cn(BTN, FOCUS)}
                disabled={state.isFetchingMore}
                onClick={onMore}
              >
                {state.isFetchingMore ? audit.loadingMore : audit.more}
              </button>
            </div>
          ) : null}
        </>
      ) : null}
    </AccountAdminFrame>
  );
}

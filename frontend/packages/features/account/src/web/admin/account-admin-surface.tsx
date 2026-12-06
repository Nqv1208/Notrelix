import * as React from "react";
import {
  ChevronRight,
  CreditCard,
  FileText,
  Lock,
  RotateCw,
  Shield,
  Sun,
  TriangleAlert,
} from "lucide-react";
import { cn } from "@notrelix/ui-web";

import type {
  AccountAdminOverview,
  AccountRoleActivity,
} from "../../core/types/account";
import { Avatar, BTN, FOCUS } from "../shared/account-parts";
import { fillCopy, pluralCopy } from "../shared/account-surface-model";
import type { AccountAdminCopy } from "./account-admin.copy";
import {
  AccountAdminForbidden,
  AccountAdminFrame,
  type AccountAdminLinks,
  isPlainClick,
  Mark,
  PANEL,
  Skeleton,
} from "./account-admin-frame";

export type { AccountAdminLinks } from "./account-admin-frame";

export type AccountAdminState =
  | { readonly status: "loading"; readonly accountName?: string | null }
  | { readonly status: "error"; readonly accountName?: string | null }
  | { readonly status: "forbidden" }
  | { readonly status: "ready"; readonly overview: AccountAdminOverview };

/**
 * Which screen an overview answer opens. The area is for Owners and Admins; every other role, a Member
 * included, is turned away before any control is drawn, so no write control is ever enabled for them.
 */
export function accountAdminStateOf(
  overview: AccountAdminOverview | null | undefined,
  isError: boolean,
): AccountAdminState {
  if (isError) return { status: "error" };
  if (!overview) return { status: "loading" };
  const role = overview.account.myRole;
  if (role !== "Owner" && role !== "Admin") return { status: "forbidden" };
  return { status: "ready", overview };
}

export interface AccountAdminSurfaceProps {
  readonly copy: AccountAdminCopy;
  readonly state: AccountAdminState;
  readonly links: AccountAdminLinks;
  readonly formatDay: (iso: string) => string;
  readonly formatTime: (iso: string) => string;
  readonly onRetry: () => void;
  readonly onHome: () => void;
  /** Plain clicks only; modified clicks keep the browser's behaviour. */
  readonly onNavigate: (href: string) => void;
}

const ACTIVITY_ID = "account-admin-activity";
const BIG = "text-greeting leading-[1.1] font-bold tracking-[-0.02em]";
const SMALL = "text-crumb leading-[1.5] text-meta-foreground";
const GRID = "grid grid-cols-4 gap-3.5 max-lg:grid-cols-2 max-sm:grid-cols-1";

function CardLink({
  href,
  label,
  onNavigate,
}: {
  href: string;
  label: string;
  onNavigate: (href: string) => void;
}) {
  const local = href.startsWith("#");
  return (
    <a
      href={href}
      className={cn(
        "mt-auto inline-flex items-center gap-1 self-start text-compact font-semibold text-link no-underline hover:underline [&_svg]:size-[15px]",
        FOCUS,
      )}
      onClick={(event) => {
        if (local || !isPlainClick(event)) return;
        event.preventDefault();
        onNavigate(href);
      }}
    >
      {label}
      <ChevronRight aria-hidden="true" />
    </a>
  );
}

function Card({
  icon,
  title,
  locked,
  children,
}: {
  icon: React.ReactNode;
  title: string;
  locked?: boolean;
  children: React.ReactNode;
}) {
  return (
    <section
      aria-label={title}
      data-locked={locked ? "true" : undefined}
      className={cn(
        "flex min-w-0 flex-col gap-2.5 rounded-[12px] border p-4",
        locked
          ? "border-dashed border-line-strong bg-background"
          : cn("border-line", PANEL),
      )}
    >
      <div className="flex items-center gap-2.5">
        <span
          aria-hidden="true"
          className="grid size-[34px] flex-none place-items-center rounded-[9px] bg-state-hover text-muted-foreground [&_svg]:size-[17px]"
        >
          {icon}
        </span>
        <b className="text-body font-[650]">{title}</b>
      </div>
      {children}
    </section>
  );
}

function sentenceOf(
  copy: AccountAdminCopy,
  entry: AccountRoleActivity,
  workspaceName: (id: string | null) => string,
): React.ReactNode[] {
  const values: Record<string, React.ReactNode> = {
    actor: <b key="actor">{entry.actorName ?? copy.activity.someone}</b>,
    role: <b key="role">{entry.roleName}</b>,
    person: entry.subjectName ?? copy.activity.aPerson,
    workspace: workspaceName(entry.workspaceId),
  };
  return copy.activity[entry.kind]
    .split(/(\{\{\w+\}\})/)
    .filter((part) => part !== "")
    .map((part, index) => {
      const key = /^\{\{(\w+)\}\}$/.exec(part)?.[1];
      return key && key in values ? (
        values[key]
      ) : (
        <React.Fragment key={`t${index}`}>{part}</React.Fragment>
      );
    });
}

export function AccountAdminSurface({
  copy,
  state,
  links,
  formatDay,
  formatTime,
  onRetry,
  onHome,
  onNavigate,
}: AccountAdminSurfaceProps) {
  if (state.status === "forbidden")
    return <AccountAdminForbidden copy={copy} onHome={onHome} />;

  const overview = state.status === "ready" ? state.overview : null;
  const accountName =
    overview?.account.name ??
    (state.status === "ready" ? null : (state.accountName ?? null));
  const workspaceCount = overview?.workspaces.length;
  const workspacesText =
    workspaceCount !== undefined
      ? pluralCopy(
          { one: copy.workspaces_one, other: copy.workspaces_other },
          workspaceCount,
        )
      : null;
  const roleTotal = overview
    ? overview.roles.builtIn + overview.roles.customActive
    : undefined;
  const workspaceName = (id: string | null) =>
    overview?.workspaces.find((w) => w.id === id)?.name ??
    copy.activity.aWorkspace;
  const isOwner = overview?.account.myRole === "Owner";
  const latest = overview?.activity[0];

  let lead: string | null = null;
  if (state.status === "loading") lead = copy.overview.loading;
  else if (state.status === "error")
    lead = accountName
      ? fillCopy(copy.overview.errorScope, { account: accountName })
      : copy.title;
  else if (overview && workspacesText)
    lead = fillCopy(
      isOwner ? copy.overview.leadOwner : copy.overview.leadAdmin,
      { account: overview.account.name, workspaces: workspacesText },
    );

  return (
    <AccountAdminFrame
      copy={copy}
      section="overview"
      overview={overview}
      accountName={accountName}
      links={links}
      onNavigate={onNavigate}
    >
      <div>
        <h2 className="m-0 text-section-heading font-[650]">
          {copy.overview.title}
        </h2>
        <p
          className="mt-[3px] mb-0 max-w-[66ch] text-compact leading-[1.5] text-meta-foreground"
          role={state.status === "loading" ? "status" : undefined}
        >
          {lead}
        </p>
      </div>

      {state.status === "error" ? (
        <div
          role="alert"
          className="flex items-center gap-2.5 rounded-[10px] bg-danger-subtle px-3.5 py-[11px] text-compact leading-[1.5] text-danger-text max-sm:flex-wrap [&>svg]:size-4 [&>svg]:flex-none"
        >
          <TriangleAlert aria-hidden="true" />
          <span className="min-w-0 flex-1">
            <b className="font-semibold text-foreground">
              {copy.overview.errorTitle}
            </b>
            <br />
            {copy.overview.errorBody}
          </span>
          <button
            type="button"
            onClick={onRetry}
            className={cn(BTN, FOCUS, "[&_svg]:size-[15px]")}
          >
            <RotateCw aria-hidden="true" />
            {copy.overview.retry}
          </button>
        </div>
      ) : null}

      {state.status === "loading" ? (
        <>
          <div aria-busy="true" className={GRID}>
            {[0, 1, 2, 3].map((i) => (
              <div
                key={i}
                className={cn(
                  "flex min-w-0 flex-col gap-2.5 rounded-[12px] border border-line p-4",
                  PANEL,
                )}
              >
                <div className="flex items-center gap-2.5">
                  <Skeleton className="size-[34px] rounded-[9px]" />
                  <Skeleton className="h-3.5 w-1/2" />
                </div>
                <Skeleton className="h-[26px] w-[30%]" />
                <Skeleton className="h-3.5 w-4/5" />
                <Skeleton className="h-3.5 w-3/5" />
              </div>
            ))}
          </div>
          <div className={cn("rounded-[12px] border border-line", PANEL)}>
            <div className="border-b border-line px-4 py-3 text-compact font-semibold">
              {copy.activity.title}
            </div>
            {[0, 1, 2].map((i) => (
              <div
                key={i}
                className={cn(
                  "flex items-start gap-3 px-4 py-3",
                  i > 0 && "border-t border-line",
                )}
              >
                <Skeleton className="size-[30px] flex-none rounded-full" />
                <span className="flex flex-1 flex-col gap-1.5">
                  <Skeleton className="h-3.5 w-3/5" />
                  <Skeleton className="h-3 w-1/5" />
                </span>
              </div>
            ))}
          </div>
        </>
      ) : null}

      {overview ? (
        <>
          <div className={GRID}>
            <Card icon={<Sun />} title={copy.cards.workspaces}>
              <span className={BIG}>{overview.workspaces.length}</span>
              <ul className="m-0 flex list-none flex-col gap-1.5 p-0 text-compact">
                {overview.workspaces.map((workspace, index) => (
                  <li
                    key={workspace.id}
                    className="flex min-w-0 items-center gap-2"
                  >
                    <Mark
                      name={workspace.name}
                      index={index}
                      className="size-[18px] rounded-[6px] text-mark-2xs"
                    />
                    <span className="min-w-0 truncate">{workspace.name}</span>
                    {workspace.memberCount !== null ? (
                      <span className="ml-auto text-crumb whitespace-nowrap text-meta-foreground">
                        {pluralCopy(
                          {
                            one: copy.people_one,
                            other: copy.people_other,
                          },
                          workspace.memberCount,
                        )}
                      </span>
                    ) : null}
                  </li>
                ))}
              </ul>
              <CardLink
                href={links.workspaces}
                label={copy.cards.openWorkspaces}
                onNavigate={onNavigate}
              />
            </Card>

            <Card icon={<Shield />} title={copy.cards.roles}>
              <span className={BIG}>{roleTotal}</span>
              <small className={SMALL}>
                {fillCopy(
                  overview.roles.archived > 0
                    ? copy.cards.rolesBody
                    : copy.cards.rolesBodyNoArchived,
                  {
                    builtIn: overview.roles.builtIn,
                    custom: overview.roles.customActive,
                    archived: overview.roles.archived,
                  },
                )}
              </small>
              {links.roles ? (
                <CardLink
                  href={links.roles}
                  label={copy.cards.openRoles}
                  onNavigate={onNavigate}
                />
              ) : null}
            </Card>

            {isOwner ? (
              <Card icon={<CreditCard />} title={copy.cards.billing}>
                <span className={BIG}>
                  {overview.plan?.name ?? copy.cards.planUnknown}
                </span>
                <small className={SMALL}>
                  {overview.plan
                    ? overview.plan.customRoles
                      ? copy.cards.planCustomRoles
                      : copy.cards.planNoCustomRoles
                    : copy.cards.planUnreadable}
                </small>
                <CardLink
                  href={links.billing}
                  label={copy.cards.openBilling}
                  onNavigate={onNavigate}
                />
              </Card>
            ) : (
              <Card icon={<Lock />} title={copy.cards.billing} locked>
                <span className={cn(BIG, "text-meta-foreground")}>
                  {copy.cards.locked}
                </span>
                <small className={SMALL}>{copy.cards.lockedBody}</small>
              </Card>
            )}

            <Card icon={<FileText />} title={copy.cards.audit}>
              <span className={BIG}>
                {latest ? formatDay(latest.occurredAt) : "—"}
              </span>
              <small className={SMALL}>
                {latest
                  ? fillCopy(copy.cards.auditLatest, {
                      event: fillCopy(copy.activity.short[latest.kind], {
                        role: latest.roleName,
                      }),
                    })
                  : copy.cards.auditNone}
              </small>
              <CardLink
                href={links.audit ?? `#${ACTIVITY_ID}`}
                label={copy.cards.openAudit}
                onNavigate={onNavigate}
              />
            </Card>
          </div>

          <section
            id={ACTIVITY_ID}
            aria-labelledby={`${ACTIVITY_ID}-title`}
            className={cn("rounded-[12px] border border-line", PANEL)}
          >
            <div className="flex items-center gap-3 border-b border-line px-4 py-3">
              <h3
                id={`${ACTIVITY_ID}-title`}
                className="m-0 flex-1 text-compact font-semibold"
              >
                {copy.activity.title}
              </h3>
              {links.audit ? (
                <a
                  href={links.audit}
                  className={cn(
                    "text-crumb font-semibold text-link no-underline hover:underline",
                    FOCUS,
                  )}
                  onClick={(event) => {
                    if (!links.audit || !isPlainClick(event)) return;
                    event.preventDefault();
                    onNavigate(links.audit);
                  }}
                >
                  {copy.activity.openAudit}
                </a>
              ) : null}
            </div>
            {overview.activity.length === 0 ? (
              <p className="m-0 px-4 py-3 text-nav leading-[1.5] text-meta-foreground">
                {copy.activity.empty}
              </p>
            ) : (
              <ul className="m-0 list-none p-0">
                {overview.activity.map((entry, index) => (
                  <li
                    key={entry.id}
                    className={cn(
                      "flex items-start gap-3 px-4 py-3 text-nav leading-[1.5]",
                      index > 0 && "border-t border-line",
                    )}
                  >
                    <Avatar
                      name={entry.actorName ?? copy.activity.someone}
                      className="size-[30px] text-xs"
                    />
                    <span className="min-w-0">
                      {sentenceOf(copy, entry, workspaceName)}
                      <small className="block text-xs text-meta-foreground">
                        {formatTime(entry.occurredAt)}
                      </small>
                    </span>
                  </li>
                ))}
              </ul>
            )}
          </section>
        </>
      ) : null}
    </AccountAdminFrame>
  );
}

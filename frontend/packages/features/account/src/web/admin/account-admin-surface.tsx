import * as React from "react";
import {
  ChevronRight,
  CreditCard,
  FileText,
  House,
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
import {
  Avatar,
  BTN,
  BTN_PRIMARY,
  FOCUS,
  initialsOf,
} from "../shared/account-parts";
import { fillCopy, pluralCopy } from "../shared/account-surface-model";
import type { AccountAdminCopy } from "./account-admin.copy";

/** The overview's state: what the page can show. */
export type AccountAdminState =
  | { readonly status: "loading"; readonly accountName?: string | null }
  | { readonly status: "error"; readonly accountName?: string | null }
  | { readonly status: "forbidden" }
  | { readonly status: "ready"; readonly overview: AccountAdminOverview };

/** Where the cards and the section navigation lead; a section without a page yet is not linked. */
export interface AccountAdminLinks {
  readonly workspaces: string;
  readonly billing: string;
  readonly roles?: string;
  readonly audit?: string;
}

export interface AccountAdminSurfaceProps {
  readonly copy: AccountAdminCopy;
  readonly state: AccountAdminState;
  readonly links: AccountAdminLinks;
  /** Formats an ISO instant as a day ("28/10") and as a time ("28/10 · 09:14") in the viewer's zone. */
  readonly formatDay: (iso: string) => string;
  readonly formatTime: (iso: string) => string;
  readonly onRetry: () => void;
  readonly onHome: () => void;
  /** Client-side navigation for plain clicks; other clicks keep the browser's behaviour. */
  readonly onNavigate: (href: string) => void;
}

const MARK_TONES = [
  "bg-mark-blue text-mark-blue-foreground",
  "bg-mark-sage text-mark-sage-foreground",
  "bg-mark-gold text-mark-gold-foreground",
  "bg-mark-coral text-mark-coral-foreground",
  "bg-mark-crimson text-mark-crimson-foreground",
] as const;

const PANEL = "bg-popover dark:bg-card";
const ACTIVITY_ID = "account-admin-activity";
const BIG = "text-greeting leading-[1.1] font-bold tracking-[-0.02em]";
const SMALL = "text-crumb leading-[1.5] text-meta-foreground";
const GRID = "grid grid-cols-4 gap-3.5 max-lg:grid-cols-2 max-sm:grid-cols-1";

function isPlainClick(event: React.MouseEvent): boolean {
  return (
    event.button === 0 &&
    !event.metaKey &&
    !event.ctrlKey &&
    !event.shiftKey &&
    !event.altKey
  );
}

function Mark({
  name,
  index,
  className,
}: {
  name: string;
  index: number;
  className: string;
}) {
  return (
    <span
      aria-hidden="true"
      className={cn(
        "grid flex-none place-items-center font-bold",
        MARK_TONES[index % MARK_TONES.length],
        className,
      )}
    >
      {initialsOf(name)}
    </span>
  );
}

function NavItem({
  href,
  current,
  icon,
  label,
  count,
  onNavigate,
}: {
  href?: string;
  current?: boolean;
  icon: React.ReactNode;
  label: string;
  count?: number;
  onNavigate: (href: string) => void;
}) {
  const className = cn(
    "flex h-[34px] flex-none items-center gap-[9px] rounded-[7px] px-2.5 text-nav font-medium whitespace-nowrap text-muted-foreground no-underline hover:bg-state-hover hover:text-foreground [&_svg]:size-4 [&_svg]:flex-none",
    current &&
      "bg-popover font-semibold text-foreground shadow-[0_0_0_1px_var(--color-line)] dark:bg-card",
    !href && !current && "cursor-default opacity-60 hover:bg-transparent",
    FOCUS,
  );
  const body = (
    <>
      {icon}
      {label}
      {count !== undefined ? (
        <span className="ml-auto pl-2 text-xs font-medium text-meta-foreground">
          {count}
        </span>
      ) : null}
    </>
  );
  if (current)
    return (
      <span aria-current="page" className={className}>
        {body}
      </span>
    );
  if (!href)
    return (
      <span aria-disabled="true" className={className}>
        {body}
      </span>
    );
  return (
    <a
      href={href}
      className={className}
      onClick={(event) => {
        if (!isPlainClick(event)) return;
        event.preventDefault();
        onNavigate(href);
      }}
    >
      {body}
    </a>
  );
}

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

function Skeleton({ className }: { className: string }) {
  return (
    <span
      aria-hidden="true"
      className={cn("block rounded-[6px] bg-state-hover", className)}
    />
  );
}

/** The parts of an activity sentence, with the actor and the role in bold. */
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

/**
 * Account administration, Overview (UC-ACC-H01; Acc-Admin-Overview, -Overview-Admin, -Loading, -Error,
 * -Forbidden): the Account's name and size, the section navigation, the workspaces, roles, plan and audit
 * cards and the newest role changes. An Account Admin sees the plan card locked; anyone else is turned away.
 */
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
    return (
      <main className="flex min-h-0 min-w-0 flex-1 items-center justify-center p-7 max-sm:p-4">
        <div
          className={cn(
            "flex max-w-[520px] flex-col items-center gap-3 rounded-[14px] border border-dashed border-line-strong px-6 py-11 text-center",
            PANEL,
          )}
        >
          <span
            aria-hidden="true"
            className="grid size-[46px] place-items-center rounded-[12px] bg-brand-subtle text-link [&_svg]:size-[22px]"
          >
            <Lock />
          </span>
          <h1 className="m-0 text-section-heading font-[650]">
            {copy.forbidden.title}
          </h1>
          <p className="m-0 max-w-[44ch] text-nav leading-[1.55] text-meta-foreground">
            {copy.forbidden.body}
          </p>
          <button
            type="button"
            onClick={onHome}
            className={cn(BTN_PRIMARY, FOCUS)}
          >
            {copy.forbidden.home}
          </button>
        </div>
      </main>
    );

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
  const scope =
    overview && workspacesText
      ? fillCopy(copy.scope, {
          account: overview.account.name,
          workspaces: workspacesText,
          people: pluralCopy(
            { one: copy.people_one, other: copy.people_other },
            overview.account.people,
          ),
        })
      : accountName;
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
    <main className="relative flex min-h-full min-w-0 flex-1 flex-col">
      <div className="border-b border-line px-7 pt-[18px] pb-4 max-sm:px-4">
        <div className="flex items-center gap-3.5">
          {accountName ? (
            <Mark
              name={accountName}
              index={0}
              className="size-10 rounded-[11px] text-compact"
            />
          ) : (
            <Skeleton className="size-10 flex-none rounded-[11px]" />
          )}
          <div className="flex min-w-0 flex-col">
            <small className="truncate text-crumb text-meta-foreground">
              {scope ?? " "}
            </small>
            <h1 className="m-0 text-account-title leading-[1.25] font-[650]">
              {copy.title}
            </h1>
          </div>
        </div>
      </div>

      <div className="flex min-h-0 flex-1 overflow-hidden max-md:flex-col">
        <nav
          aria-label={copy.navLabel}
          className="box-border flex w-[212px] flex-none flex-col gap-0.5 border-r border-line px-3 py-4 max-md:w-full max-md:flex-row max-md:overflow-x-auto max-md:border-r-0 max-md:border-b max-md:py-2"
        >
          <NavItem
            current
            icon={<House aria-hidden="true" />}
            label={copy.nav.overview}
            onNavigate={onNavigate}
          />
          <NavItem
            href={links.workspaces}
            icon={<Sun aria-hidden="true" />}
            label={copy.nav.workspaces}
            count={workspaceCount}
            onNavigate={onNavigate}
          />
          <NavItem
            href={links.roles}
            icon={<Shield aria-hidden="true" />}
            label={copy.nav.roles}
            count={roleTotal}
            onNavigate={onNavigate}
          />
          <div
            aria-hidden="true"
            className="mx-1.5 my-2 h-px flex-none bg-line max-md:hidden"
          />
          <NavItem
            href={isOwner ? links.billing : undefined}
            icon={<CreditCard aria-hidden="true" />}
            label={copy.nav.billing}
            onNavigate={onNavigate}
          />
          <NavItem
            href={links.audit}
            icon={<FileText aria-hidden="true" />}
            label={copy.nav.audit}
            onNavigate={onNavigate}
          />
        </nav>

        <div className="relative flex min-w-0 flex-1 flex-col gap-4 overflow-auto px-7 pt-[22px] pb-8 max-sm:px-4">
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
                        <span className="min-w-0 truncate">
                          {workspace.name}
                        </span>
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
        </div>
      </div>
    </main>
  );
}

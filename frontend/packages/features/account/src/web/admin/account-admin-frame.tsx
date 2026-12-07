import * as React from "react";
import {
  CreditCard,
  FileText,
  Globe,
  House,
  Lock,
  Route,
  Settings,
  Shield,
  Sun,
  TriangleAlert,
  Users,
} from "lucide-react";
import { cn } from "@notrelix/ui-web";

import type {
  AccountAdminOverview,
  AccountRoleName,
} from "../../core/types/account";
import { BTN_PRIMARY, FOCUS, initialsOf } from "../shared/account-parts";
import { fillCopy, pluralCopy } from "../shared/account-surface-model";
import type { AccountAdminCopy } from "./account-admin.copy";

/** A section without a page yet is left out and shown unlinked. */
export interface AccountAdminLinks {
  readonly overview?: string;
  readonly workspaces: string;
  readonly billing: string;
  readonly roles?: string;
  readonly audit?: string;
  readonly general?: string;
  readonly members?: string;
  readonly region?: string;
  readonly routes?: string;
  readonly danger?: string;
}

export type AccountAdminSection =
  | "overview"
  | "roles"
  | "audit"
  | "general"
  | "members"
  | "region"
  | "routes"
  | "danger";

const MARK_TONES = [
  "bg-mark-blue text-mark-blue-foreground",
  "bg-mark-sage text-mark-sage-foreground",
  "bg-mark-gold text-mark-gold-foreground",
  "bg-mark-coral text-mark-coral-foreground",
  "bg-mark-crimson text-mark-crimson-foreground",
] as const;

export const PANEL = "bg-popover dark:bg-card";

export function isPlainClick(event: React.MouseEvent): boolean {
  return (
    event.button === 0 &&
    !event.metaKey &&
    !event.ctrlKey &&
    !event.shiftKey &&
    !event.altKey
  );
}

export function Mark({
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

export function Skeleton({ className }: { className: string }) {
  return (
    <span
      aria-hidden="true"
      className={cn("block rounded-[6px] bg-state-hover", className)}
    />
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

export function AccountAdminForbidden({
  copy,
  onHome,
}: {
  copy: AccountAdminCopy;
  onHome: () => void;
}) {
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
}

export interface AccountAdminFrameProps {
  readonly copy: AccountAdminCopy;
  readonly section: AccountAdminSection;
  readonly overview: AccountAdminOverview | null;
  readonly accountName: string | null;
  /** The caller's role when the page read it itself (the overview is not loaded there). */
  readonly myRole?: AccountRoleName | null;
  readonly links: AccountAdminLinks;
  readonly onNavigate: (href: string) => void;
  readonly children: React.ReactNode;
}

export function AccountAdminFrame({
  copy,
  section,
  overview,
  accountName,
  myRole,
  links,
  onNavigate,
  children,
}: AccountAdminFrameProps) {
  const name = overview?.account.name ?? accountName;
  const workspaceCount = overview?.workspaces.length;
  const scope =
    overview && workspaceCount !== undefined
      ? fillCopy(copy.scope, {
          account: overview.account.name,
          workspaces: pluralCopy(
            { one: copy.workspaces_one, other: copy.workspaces_other },
            workspaceCount,
          ),
          people: pluralCopy(
            { one: copy.people_one, other: copy.people_other },
            overview.account.people,
          ),
        })
      : name;
  const roleTotal = overview
    ? overview.roles.builtIn + overview.roles.customActive
    : undefined;
  const role = overview?.account.myRole ?? myRole ?? null;
  const isOwner = role === "Owner";
  // Unknown while loading: the page itself shows the refusal.
  const canAdmin = role === null || role === "Owner" || role === "Admin";
  const nav = copy.administration.nav;

  return (
    <main className="relative flex min-h-full min-w-0 flex-1 flex-col">
      <div className="border-b border-line px-7 pt-[18px] pb-4 max-sm:px-4">
        <div className="flex items-center gap-3.5">
          {name ? (
            <Mark
              name={name}
              index={0}
              className="size-10 rounded-[11px] text-compact"
            />
          ) : (
            <Skeleton className="size-10 flex-none rounded-[11px]" />
          )}
          <div className="flex min-w-0 flex-col">
            <small className="truncate text-crumb text-meta-foreground">
              {scope ?? " "}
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
            current={section === "overview"}
            href={links.overview}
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
            current={section === "general"}
            href={links.general}
            icon={<Settings aria-hidden="true" />}
            label={nav.general}
            onNavigate={onNavigate}
          />
          <NavItem
            current={section === "members"}
            href={canAdmin ? links.members : undefined}
            icon={<Users aria-hidden="true" />}
            label={nav.members}
            onNavigate={onNavigate}
          />
          <NavItem
            current={section === "roles"}
            href={links.roles}
            icon={<Shield aria-hidden="true" />}
            label={copy.nav.roles}
            count={roleTotal}
            onNavigate={onNavigate}
          />
          <NavItem
            current={section === "region"}
            href={canAdmin ? links.region : undefined}
            icon={<Globe aria-hidden="true" />}
            label={nav.region}
            onNavigate={onNavigate}
          />
          <NavItem
            current={section === "routes"}
            href={canAdmin ? links.routes : undefined}
            icon={<Route aria-hidden="true" />}
            label={nav.routes}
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
            current={section === "audit"}
            href={links.audit}
            icon={<FileText aria-hidden="true" />}
            label={copy.nav.audit}
            onNavigate={onNavigate}
          />
          {isOwner ? (
            <NavItem
              current={section === "danger"}
              href={links.danger}
              icon={<TriangleAlert aria-hidden="true" />}
              label={nav.danger}
              onNavigate={onNavigate}
            />
          ) : null}
        </nav>

        <div className="relative flex min-w-0 flex-1 flex-col gap-4 overflow-auto px-7 pt-[22px] pb-8 max-sm:px-4">
          {children}
        </div>
      </div>
    </main>
  );
}

import * as React from "react";
import {
  Check,
  CircleMinus,
  CreditCard,
  Eye,
  Info,
  Archive,
  Building2,
  Ellipsis,
  Lock,
  Pencil,
  Plus,
  RotateCw,
  Shield,
  ShieldCheck,
  SlidersHorizontal,
  TriangleAlert,
  Zap,
} from "lucide-react";
import {
  cn,
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
  Sheet,
  SheetContent,
  SheetDescription,
  SheetTitle,
} from "@notrelix/ui-web";

import {
  BUILT_IN_ROLES,
  groupByArea,
  type BuiltInRole,
  type ArchiveDestination,
  type CustomRole,
  type PermissionCatalogAction,
  type RoleBaselineCell,
} from "../../core/roles";
import type { AccountAdminOverview } from "../../core/types/account";
import {
  BTN,
  BTN_PRIMARY,
  BTN_SM,
  FOCUS,
  Toast,
} from "../shared/account-parts";
import { RoleArchiveDialog } from "./account-role-archive-dialog";
import { fillCopy, pluralCopy } from "../shared/account-surface-model";
import type { AccountAdminCopy } from "./account-admin.copy";
import {
  AccountAdminForbidden,
  AccountAdminFrame,
  type AccountAdminLinks,
  isPlainClick,
  PANEL,
  Skeleton,
} from "./account-admin-frame";

export type AccountRolesState =
  | { readonly status: "loading" }
  | { readonly status: "error" }
  | { readonly status: "forbidden" }
  | {
      readonly status: "ready";
      readonly roles: readonly CustomRole[];
      readonly catalog: readonly PermissionCatalogAction[];
    };

/** The words for catalog actions and areas belong to Governance; the host passes them in. */
export interface PermissionWords {
  readonly action: (action: string) => string;
  readonly area: (area: string) => string;
}

export interface AccountRolesSurfaceProps {
  readonly copy: AccountAdminCopy;
  readonly state: AccountRolesState;
  readonly overview: AccountAdminOverview | null;
  readonly links: AccountAdminLinks;
  readonly words: PermissionWords;
  readonly onRetry: () => void;
  readonly onHome: () => void;
  readonly onNavigate: (href: string) => void;
  /** Where creating and changing a role happen; absent when the person can only look. */
  readonly editing?: {
    readonly newHref: string;
    readonly roleHref: (roleId: string) => string;
    readonly usageHref?: (roleId: string) => string;
    readonly onArchive?: (
      role: CustomRole,
      destination: ArchiveDestination | null,
      idempotencyKey: string,
    ) => Promise<unknown>;
  } | null;
}

type Viewed =
  | { readonly kind: "builtIn"; readonly role: BuiltInRole }
  | { readonly kind: "custom"; readonly role: CustomRole };

type Tone = "builtIn" | "custom" | "guest";

const BUILT_IN_ROW =
  "grid grid-cols-[minmax(0,1fr)_164px_124px_minmax(0,0.6fr)_120px] items-center gap-4 px-4 max-lg:grid-cols-[minmax(0,1fr)_auto] [&>:last-child]:justify-self-end max-lg:gap-2";
const CUSTOM_ROW =
  "grid grid-cols-[minmax(0,1fr)_114px_134px_164px_120px] items-center gap-4 px-4 max-lg:grid-cols-[minmax(0,1fr)_auto] [&>:last-child]:justify-self-end max-lg:gap-2";
const HEAD =
  "h-9 rounded-t-[12px] border-b border-line bg-background text-xs font-semibold text-meta-foreground max-lg:hidden";
const PILL =
  "inline-flex h-[22px] items-center rounded-[5px] px-2 text-frame-cap font-semibold whitespace-nowrap";
const SECTION_LABEL = "m-0 text-compact font-semibold text-muted-foreground";
const NOTE =
  "m-0 flex gap-2.5 rounded-[12px] border border-line px-4 py-3 text-compact leading-[1.55] text-muted-foreground [&>svg]:mt-[3px] [&>svg]:size-3.5 [&>svg]:flex-none";

function RoleMark({ tone }: { tone: Tone }) {
  return (
    <span
      aria-hidden="true"
      className={cn(
        "grid size-[34px] flex-none place-items-center rounded-[9px] [&_svg]:size-4",
        tone === "builtIn" && "bg-state-hover text-muted-foreground",
        tone === "custom" && "bg-brand-subtle text-link",
        tone === "guest" && "bg-warning-subtle text-warning-text",
      )}
    >
      {tone === "builtIn" ? <Shield /> : <ShieldCheck />}
    </span>
  );
}

function StatusPill({
  copy,
  archived = false,
  frozen = false,
}: {
  copy: AccountAdminCopy;
  archived?: boolean;
  frozen?: boolean;
}) {
  return (
    <span
      className={cn(
        PILL,
        frozen
          ? "gap-1 bg-warning-subtle text-warning-text [&_svg]:size-3"
          : archived
            ? "bg-state-hover text-muted-foreground"
            : "bg-success-subtle text-success-text",
      )}
    >
      {frozen ? <Lock aria-hidden="true" /> : null}
      {frozen
        ? copy.roles.frozen.status
        : archived
          ? copy.roles.archived
          : copy.roles.active}
    </span>
  );
}

function NameCell({
  name,
  body,
  tone,
  muted,
  href,
  onNavigate,
}: {
  name: string;
  body: string | null;
  tone: Tone;
  muted?: boolean;
  href?: string;
  onNavigate?: (href: string) => void;
}) {
  return (
    <span className="flex min-w-0 items-center gap-3">
      <RoleMark tone={tone} />
      <span className="min-w-0">
        <b
          className={cn(
            "block truncate text-body font-semibold",
            muted && "font-medium text-muted-foreground",
          )}
        >
          {href && onNavigate ? (
            <a
              href={href}
              onClick={(event) => {
                if (!isPlainClick(event)) return;
                event.preventDefault();
                onNavigate(href);
              }}
              className={cn("text-foreground hover:underline", FOCUS)}
            >
              {name}
            </a>
          ) : (
            name
          )}
        </b>
        {body ? (
          <small className="block truncate text-xs text-meta-foreground">
            {body}
          </small>
        ) : null}
      </span>
    </span>
  );
}

/** What a role holds for one action: the base role's default, then the custom role's change. */
export function cellFor(
  entry: PermissionCatalogAction,
  viewed: Viewed,
): { cell: RoleBaselineCell; changed: boolean } {
  if (viewed.kind === "builtIn")
    return { cell: entry.baseline[viewed.role], changed: false };
  const base = entry.baseline[viewed.role.baseRole];
  if (viewed.role.addedActions.includes(entry.action))
    return { cell: "allow", changed: base !== "allow" };
  if (viewed.role.removedActions.includes(entry.action))
    return { cell: "deny", changed: base !== "deny" };
  return { cell: base, changed: false };
}

function PermissionSheet({
  copy,
  viewed,
  catalog,
  words,
  inWorkspaces,
  onClose,
}: {
  copy: AccountAdminCopy;
  viewed: Viewed | null;
  catalog: readonly PermissionCatalogAction[];
  words: PermissionWords;
  inWorkspaces: string | null;
  onClose: () => void;
}) {
  const roles = copy.roles;
  const groups = React.useMemo(() => groupByArea(catalog), [catalog]);
  const name = !viewed
    ? ""
    : viewed.kind === "builtIn"
      ? roles.builtIn[viewed.role].name
      : viewed.role.name;
  const baseName =
    viewed?.kind === "custom" ? roles.builtIn[viewed.role.baseRole].name : "";
  const subtitle = !viewed
    ? ""
    : viewed.kind === "custom"
      ? fillCopy(roles.sheetCustom, { base: baseName })
      : inWorkspaces
        ? fillCopy(roles.sheetBuiltIn, { workspaces: inWorkspaces })
        : roles.readOnly;

  return (
    <Sheet open={viewed !== null} onOpenChange={(open) => !open && onClose()}>
      <SheetContent
        side="right"
        className="w-[560px] max-w-full gap-0 p-0 data-[side=right]:w-[560px] data-[side=right]:sm:max-w-[560px]"
      >
        <div className="flex flex-none flex-col gap-0.5 border-b border-line px-5 pt-[18px] pr-12 pb-3.5">
          <SheetTitle className="m-0 text-section-heading font-[650]">
            {fillCopy(roles.sheetTitle, { role: name })}
          </SheetTitle>
          <SheetDescription className="m-0 text-crumb text-meta-foreground">
            {subtitle}
          </SheetDescription>
        </div>
        <div className="flex min-h-0 flex-1 flex-col gap-4 overflow-auto px-5 py-3">
          <p className={cn(NOTE, "rounded-[10px] px-3.5 py-2.5")}>
            <Info aria-hidden="true" />
            {roles.sheetNote}
          </p>
          {viewed
            ? groups.map((group) => (
                <section key={group.area} aria-label={words.area(group.area)}>
                  <h3 className="m-0 mb-1 text-compact font-semibold text-muted-foreground">
                    {words.area(group.area)}
                  </h3>
                  <ul className="m-0 list-none p-0">
                    {group.actions.map((entry) => {
                      const { cell, changed } = cellFor(entry, viewed);
                      return (
                        <li
                          key={entry.action}
                          className="flex min-h-[30px] items-center gap-2.5 text-nav [&>svg]:size-4 [&>svg]:flex-none"
                        >
                          {cell === "allow" ? (
                            <Check
                              aria-hidden="true"
                              className="text-success-text"
                            />
                          ) : cell === "level" ? (
                            <SlidersHorizontal
                              aria-hidden="true"
                              className="text-link"
                            />
                          ) : (
                            <CircleMinus
                              aria-hidden="true"
                              className="text-meta-foreground"
                            />
                          )}
                          <span className="min-w-0 flex-1">
                            {words.action(entry.action)}
                            {changed ? (
                              <small className="ml-2 text-xs font-semibold text-link">
                                {fillCopy(roles.changedFromBase, {
                                  base: baseName,
                                })}
                              </small>
                            ) : null}
                          </span>
                          <span
                            className={cn(
                              "text-crumb whitespace-nowrap",
                              cell === "allow" && "text-success-text",
                              cell === "level" && "text-link",
                              cell === "deny" && "text-meta-foreground",
                            )}
                          >
                            {roles.cells[cell]}
                          </span>
                        </li>
                      );
                    })}
                  </ul>
                </section>
              ))
            : null}
        </div>
        <div className="flex flex-none justify-end border-t border-line px-5 py-3">
          <button type="button" className={cn(BTN, FOCUS)} onClick={onClose}>
            {roles.close}
          </button>
        </div>
      </SheetContent>
    </Sheet>
  );
}

function PlanGate({
  copy,
  plan,
  compareHref,
  onNavigate,
}: {
  copy: AccountAdminCopy;
  plan: string;
  compareHref: string | null;
  onNavigate: (href: string) => void;
}) {
  const gate = copy.roles.plan;
  return (
    <div
      className={cn(
        "grid grid-cols-[minmax(0,1.5fr)_minmax(0,1fr)] overflow-hidden rounded-[12px] border border-line max-lg:grid-cols-1",
        PANEL,
      )}
    >
      <div className="flex flex-col gap-3 px-7 py-6 max-sm:px-4">
        <span className="flex items-center gap-2 text-crumb font-semibold text-muted-foreground [&>svg]:size-3.5">
          <CreditCard aria-hidden="true" />
          {fillCopy(gate.current, { plan })}
        </span>
        <h3 className="m-0 text-account-title font-[650]">{gate.title}</h3>
        <p className="m-0 text-nav leading-[1.6] text-muted-foreground">
          {gate.body}
        </p>
        <ul className="m-0 flex list-none flex-col gap-2 p-0">
          {Object.values(gate.points).map((point) => (
            <li
              key={point.strong}
              className="flex gap-2.5 text-nav leading-[1.55] [&>svg]:mt-[3px] [&>svg]:size-4 [&>svg]:flex-none"
            >
              <Check aria-hidden="true" className="text-link" />
              <span>
                <b className="font-semibold">{point.strong}</b>
                {point.rest}
              </span>
            </li>
          ))}
        </ul>
        {compareHref ? (
          <div>
            <a
              href={compareHref}
              className={cn(
                BTN_PRIMARY,
                FOCUS,
                "no-underline [&_svg]:size-3.5",
              )}
              onClick={(event) => {
                if (!isPlainClick(event)) return;
                event.preventDefault();
                onNavigate(compareHref);
              }}
            >
              <Zap aria-hidden="true" />
              {gate.compare}
            </a>
          </div>
        ) : null}
        <p className="m-0 text-crumb leading-[1.55] text-meta-foreground">
          {gate.footnote}
        </p>
      </div>
      <div className="flex flex-col gap-1 border-l border-line bg-background px-6 py-6 max-lg:border-t max-lg:border-l-0">
        <h4 className="m-0 mb-2 text-compact font-semibold text-muted-foreground">
          {gate.examplesTitle}
        </h4>
        <ul className="m-0 list-none p-0">
          {Object.values(gate.examples).map((example) => (
            <li
              key={example.name}
              className="flex items-center gap-2.5 border-t border-line py-3 [&>svg]:size-4 [&>svg]:flex-none [&>svg]:text-muted-foreground"
            >
              <ShieldCheck aria-hidden="true" />
              <span className="min-w-0 flex-1">
                <b className="block text-compact font-semibold">
                  {example.name}
                </b>
                <small className="block text-xs text-meta-foreground">
                  {example.detail}
                </small>
              </span>
              <span
                className={cn(PILL, "bg-state-hover text-muted-foreground")}
              >
                {gate.example}
              </span>
            </li>
          ))}
        </ul>
        <p className="m-0 mt-3 text-crumb leading-[1.55] text-meta-foreground">
          {fillCopy(gate.stillAvailable, { plan })}
        </p>
      </div>
    </div>
  );
}

function CustomRow({
  copy,
  role,
  first,
  onView,
  href,
  onNavigate,
  onArchive,
  usageHref,
  frozen = false,
}: {
  copy: AccountAdminCopy;
  role: CustomRole;
  first: boolean;
  onView: () => void;
  href?: string;
  onNavigate: (href: string) => void;
  onArchive?: () => void;
  usageHref?: string;
  frozen?: boolean;
}) {
  const roles = copy.roles;
  const isArchived = role.status === "Archived";
  return (
    <li
      className={cn(
        CUSTOM_ROW,
        "min-h-[66px] py-2.5",
        !first && "border-t border-line",
      )}
    >
      <NameCell
        name={role.name}
        body={role.description}
        tone={role.baseRole === "Guest" ? "guest" : "custom"}
        muted={isArchived}
        href={isArchived ? undefined : href}
        onNavigate={onNavigate}
      />
      <span className="text-nav max-lg:hidden">
        {roles.builtIn[role.baseRole].name}
      </span>
      <span className="flex flex-col items-start gap-1 max-lg:hidden">
        {role.addedActions.length > 0 ? (
          <span className={cn(PILL, "bg-brand-subtle text-link")}>
            {fillCopy(roles.added, { count: role.addedActions.length })}
          </span>
        ) : null}
        {role.removedActions.length > 0 ? (
          <span className={cn(PILL, "bg-danger-subtle text-danger-text")}>
            {fillCopy(roles.removed, { count: role.removedActions.length })}
          </span>
        ) : null}
      </span>
      <span className="flex items-center gap-2.5 text-nav max-lg:hidden">
        {role.memberCount > 0 ? (
          pluralCopy(
            { one: roles.people_one, other: roles.people_other },
            role.memberCount,
          )
        ) : (
          <span className="text-meta-foreground">{roles.nobody}</span>
        )}
        {isArchived ? <StatusPill copy={copy} archived /> : null}
      </span>
      {frozen && !isArchived ? (
        <span className="flex items-center gap-1.5">
          <StatusPill copy={copy} frozen />
          <button
            type="button"
            disabled
            aria-label={`${copy.archive.editRole}: ${role.name}`}
            className={cn(BTN_SM, "disabled:opacity-45")}
          >
            {copy.archive.edit}
          </button>
          <button
            type="button"
            disabled
            aria-label={fillCopy(copy.archive.more, { role: role.name })}
            className={cn(
              BTN_SM,
              "w-7 justify-center px-0 disabled:opacity-45 [&_svg]:size-4",
            )}
          >
            <Ellipsis aria-hidden="true" />
          </button>
        </span>
      ) : (href || onArchive) && !isArchived ? (
        <RowActions
          copy={copy}
          role={role}
          href={href}
          onNavigate={onNavigate}
          onView={onView}
          onArchive={onArchive}
          usageHref={usageHref}
        />
      ) : (
        <ViewButton
          copy={copy}
          label={`${roles.viewPermissions}: ${role.name}`}
          onClick={onView}
        />
      )}
    </li>
  );
}

const MENU_ITEM =
  "flex items-start gap-2.5 rounded-[7px] px-2.5 py-2 text-compact [&_svg]:mt-0.5 [&_svg]:size-4 [&_svg]:flex-none";

function RowActions({
  copy,
  role,
  href,
  onNavigate,
  onView,
  onArchive,
  usageHref,
}: {
  copy: AccountAdminCopy;
  role: CustomRole;
  href?: string;
  onNavigate: (href: string) => void;
  onView: () => void;
  onArchive?: () => void;
  usageHref?: string;
}) {
  const a = copy.archive;
  return (
    <span className="flex items-center gap-1.5">
      {href ? (
        <a
          href={href}
          aria-label={`${a.editRole}: ${role.name}`}
          onClick={(event) => {
            if (!isPlainClick(event)) return;
            event.preventDefault();
            onNavigate(href);
          }}
          className={cn(BTN_SM, FOCUS)}
        >
          {a.edit}
        </a>
      ) : null}
      <DropdownMenu>
        <DropdownMenuTrigger asChild>
          <button
            type="button"
            aria-label={fillCopy(a.more, { role: role.name })}
            className={cn(
              BTN_SM,
              FOCUS,
              "w-7 justify-center px-0 [&_svg]:size-4",
            )}
          >
            <Ellipsis aria-hidden="true" />
          </button>
        </DropdownMenuTrigger>
        <DropdownMenuContent
          align="end"
          className="w-[300px] rounded-[12px] border-line-strong p-1.5"
        >
          <DropdownMenuItem className={MENU_ITEM} onSelect={onView}>
            <Eye aria-hidden="true" />
            {a.view}
          </DropdownMenuItem>
          {href ? (
            <DropdownMenuItem
              className={MENU_ITEM}
              onSelect={() => onNavigate(href)}
            >
              <Pencil aria-hidden="true" />
              {a.editRole}
            </DropdownMenuItem>
          ) : null}
          {usageHref ? (
            <DropdownMenuItem
              className={MENU_ITEM}
              onSelect={() => onNavigate(usageHref)}
            >
              <Building2 aria-hidden="true" />
              {copy.editor.tabUsage}
            </DropdownMenuItem>
          ) : null}
          {onArchive ? (
            <>
              <DropdownMenuSeparator />
              <DropdownMenuItem className={MENU_ITEM} onSelect={onArchive}>
                <Archive aria-hidden="true" />
                <span className="min-w-0">
                  <b className="block font-medium">{a.archive}</b>
                  <small className="block text-xs text-meta-foreground">
                    {role.memberCount > 0
                      ? pluralCopy(
                          {
                            one: a.archiveHint_one,
                            other: a.archiveHint_other,
                          },
                          role.memberCount,
                        )
                      : a.archiveHintNone}
                  </small>
                </span>
              </DropdownMenuItem>
            </>
          ) : null}
        </DropdownMenuContent>
      </DropdownMenu>
    </span>
  );
}

function ViewButton({
  copy,
  label,
  onClick,
}: {
  copy: AccountAdminCopy;
  label: string;
  onClick: () => void;
}) {
  return (
    <button
      type="button"
      aria-label={label}
      className={cn(BTN_SM, FOCUS, "[&_svg]:size-[15px]")}
      onClick={onClick}
    >
      <Eye aria-hidden="true" />
      {copy.roles.viewPermissions}
    </button>
  );
}

export function AccountRolesSurface({
  copy,
  state,
  overview,
  links,
  words,
  onRetry,
  onHome,
  onNavigate,
  editing = null,
}: AccountRolesSurfaceProps) {
  const [tab, setTab] = React.useState<"active" | "archived">("active");
  const [viewed, setViewed] = React.useState<Viewed | null>(null);
  const [archiving, setArchiving] = React.useState<CustomRole | null>(null);
  const [archivedNotice, setArchivedNotice] = React.useState<string | null>(
    null,
  );
  React.useEffect(() => {
    if (!archivedNotice) return;
    const timer = window.setTimeout(() => setArchivedNotice(null), 8000);
    return () => window.clearTimeout(timer);
  }, [archivedNotice]);

  if (state.status === "forbidden")
    return <AccountAdminForbidden copy={copy} onHome={onHome} />;

  const roles = copy.roles;
  const ready = state.status === "ready" ? state : null;
  const active = ready?.roles.filter((r) => r.status === "Active") ?? [];
  const archived = ready?.roles.filter((r) => r.status === "Archived") ?? [];
  const shown = tab === "active" ? active : archived;
  const plan = overview?.plan ?? null;
  // A downgraded Account keeps its roles; only an Account that never had them sees the plan gate.
  const gated =
    ready !== null &&
    plan !== null &&
    !plan.customRoles &&
    ready.roles.length === 0;
  const creatable =
    editing !== null && ready !== null && !gated && plan?.customRoles !== false
      ? editing
      : null;
  // The server still archives on a smaller plan, but the frozen design keeps every change closed.
  const archivable = creatable;
  const frozenRoles =
    ready !== null && !gated && plan?.customRoles === false
      ? ready.roles.filter((r) => r.status === "Active")
      : [];
  const frozen = frozenRoles.length > 0;
  const frozenPeople = frozenRoles.reduce((n, r) => n + r.memberCount, 0);
  const inWorkspaces = overview
    ? pluralCopy(
        { one: roles.inWorkspaces_one, other: roles.inWorkspaces_other },
        overview.workspaces.length,
      )
    : null;

  return (
    <AccountAdminFrame
      copy={copy}
      section="roles"
      overview={overview}
      accountName={overview?.account.name ?? null}
      links={links}
      onNavigate={onNavigate}
    >
      <div className="flex items-start gap-4 max-sm:flex-wrap">
        <div className="min-w-0 flex-1">
          <h2 className="m-0 text-section-heading font-[650]">{roles.title}</h2>
          <p className="mt-[3px] mb-0 max-w-[66ch] text-compact leading-[1.5] text-meta-foreground">
            {fillCopy(roles.intro, { account: overview?.account.name ?? "" })}
            {state.status === "loading" ? (
              <span role="status" className="sr-only">
                {roles.loading}
              </span>
            ) : null}
          </p>
        </div>
        {creatable ? (
          <a
            href={creatable.newHref}
            onClick={(event) => {
              if (!isPlainClick(event)) return;
              event.preventDefault();
              onNavigate(creatable.newHref);
            }}
            className={cn(BTN_PRIMARY, FOCUS, "[&_svg]:size-[15px]")}
          >
            <Plus aria-hidden="true" />
            {roles.create}
          </a>
        ) : editing && frozen ? (
          <button
            type="button"
            disabled
            className={cn(
              BTN_PRIMARY,
              "disabled:opacity-45 [&_svg]:size-[15px]",
            )}
          >
            <Plus aria-hidden="true" />
            {roles.create}
          </button>
        ) : null}
      </div>

      {frozen && plan ? (
        <div
          role="status"
          className="flex items-center gap-2.5 rounded-[10px] bg-warning-subtle px-3.5 py-[11px] text-compact leading-[1.5] text-warning-text max-sm:flex-wrap [&>svg]:size-4 [&>svg]:flex-none"
        >
          <TriangleAlert aria-hidden="true" />
          <span className="min-w-0 flex-1">
            <b className="font-semibold">
              {pluralCopy(
                {
                  one: roles.frozen.bannerStrong_one,
                  other: roles.frozen.bannerStrong_other,
                },
                frozenRoles.length,
                { plan: plan.name },
              )}
            </b>
            {pluralCopy(
              {
                one: roles.frozen.banner_one,
                other: roles.frozen.banner_other,
              },
              frozenPeople,
            )}
          </span>
          {links.billing && overview?.account.myRole === "Owner" ? (
            <a
              href={links.billing}
              onClick={(event) => {
                if (!isPlainClick(event) || !links.billing) return;
                event.preventDefault();
                onNavigate(links.billing);
              }}
              className={cn(BTN_SM, FOCUS)}
            >
              {roles.frozen.compare}
            </a>
          ) : null}
        </div>
      ) : null}

      {state.status === "error" ? (
        <div
          role="alert"
          className="flex items-center gap-2.5 rounded-[10px] bg-danger-subtle px-3.5 py-[11px] text-compact leading-[1.5] text-danger-text max-sm:flex-wrap [&>svg]:size-4 [&>svg]:flex-none"
        >
          <TriangleAlert aria-hidden="true" />
          <span className="min-w-0 flex-1">
            <b className="font-semibold text-foreground">{roles.errorTitle}</b>
            <br />
            {roles.errorBody}
          </span>
          <button
            type="button"
            onClick={onRetry}
            className={cn(BTN, FOCUS, "[&_svg]:size-[15px]")}
          >
            <RotateCw aria-hidden="true" />
            {roles.retry}
          </button>
        </div>
      ) : null}

      <div className="flex items-baseline justify-between gap-3">
        <h3 className={SECTION_LABEL}>{roles.builtInHeading}</h3>
        <span className="text-crumb text-meta-foreground">
          {roles.builtInNote}
        </span>
      </div>
      <div className={cn("rounded-[12px] border border-line", PANEL)}>
        <div className={cn(BUILT_IN_ROW, HEAD)}>
          <span>{roles.columns.role}</span>
          <span>{roles.columns.reach}</span>
          <span>{roles.columns.status}</span>
          <span>{roles.columns.kind}</span>
          <span />
        </div>
        <ul aria-label={roles.builtInHeading} className="m-0 list-none p-0">
          {BUILT_IN_ROLES.map((role, index) => (
            <li
              key={role}
              className={cn(
                BUILT_IN_ROW,
                "min-h-[66px] py-2.5",
                index > 0 && "border-t border-line",
              )}
            >
              <NameCell
                name={roles.builtIn[role].name}
                body={roles.builtIn[role].body}
                tone="builtIn"
              />
              <span className="text-xs text-meta-foreground max-lg:hidden">
                {inWorkspaces ?? <Skeleton className="h-3 w-[86px]" />}
              </span>
              <span className="max-lg:hidden">
                <StatusPill copy={copy} archived={false} />
              </span>
              <span className="flex items-center gap-1.5 text-crumb text-meta-foreground max-lg:hidden [&>svg]:size-3.5">
                <Lock aria-hidden="true" />
                {roles.readOnly}
              </span>
              {ready ? (
                <ViewButton
                  copy={copy}
                  label={`${roles.viewPermissions}: ${roles.builtIn[role].name}`}
                  onClick={() => setViewed({ kind: "builtIn", role })}
                />
              ) : (
                <Skeleton className="h-7 w-[104px]" />
              )}
            </li>
          ))}
        </ul>
      </div>

      <div className="flex items-baseline justify-between gap-3">
        <h3 className={SECTION_LABEL}>
          {frozen ? roles.frozen.heading : roles.customHeading}
        </h3>
        {frozen ? (
          <span className="text-crumb text-meta-foreground">
            {roles.frozen.hint}
          </span>
        ) : gated ? (
          <span className="text-crumb text-meta-foreground">
            {roles.plan.enterprise}
          </span>
        ) : ready && ready.roles.length === 0 ? (
          <span className="text-crumb text-meta-foreground">
            {pluralCopy({ one: roles.roles_one, other: roles.roles_other }, 0)}
          </span>
        ) : null}
      </div>

      {state.status === "loading" ? (
        <div
          aria-busy="true"
          className={cn("rounded-[12px] border border-line", PANEL)}
        >
          {[0, 1, 2].map((i) => (
            <div
              key={i}
              className={cn(
                CUSTOM_ROW,
                "min-h-[66px] py-2.5",
                i > 0 && "border-t border-line",
              )}
            >
              <span className="flex items-center gap-3">
                <Skeleton className="size-[34px] rounded-[9px]" />
                <Skeleton className="h-3 w-[46%]" />
              </span>
              <Skeleton className="h-3 w-[70px] max-lg:hidden" />
              <Skeleton className="h-5 w-[64px] max-lg:hidden" />
              <Skeleton className="h-3 w-[60px] max-lg:hidden" />
              <Skeleton className="h-7 w-[104px]" />
            </div>
          ))}
        </div>
      ) : null}

      {gated && plan ? (
        <PlanGate
          copy={copy}
          plan={plan.name}
          compareHref={
            overview?.account.myRole === "Owner" ? links.billing : null
          }
          onNavigate={onNavigate}
        />
      ) : null}

      {ready && !gated && ready.roles.length === 0 ? (
        <div
          className={cn(
            "flex flex-col items-center gap-2 rounded-[12px] border border-dashed border-line-strong px-6 py-10 text-center",
            PANEL,
          )}
        >
          <span
            aria-hidden="true"
            className="grid size-11 place-items-center rounded-[12px] bg-brand-subtle text-link [&_svg]:size-[22px]"
          >
            <ShieldCheck />
          </span>
          <b className="mt-1 text-body font-[650]">{roles.emptyTitle}</b>
          <p className="m-0 mb-1.5 max-w-[52ch] text-compact leading-[1.5] text-meta-foreground">
            {roles.emptyBody}
          </p>
          <button
            type="button"
            className={cn(BTN, FOCUS, "[&_svg]:size-[15px]")}
            onClick={() => setViewed({ kind: "builtIn", role: "Member" })}
          >
            <Eye aria-hidden="true" />
            {roles.emptyViewBuiltIn}
          </button>
        </div>
      ) : null}

      {ready && ready.roles.length > 0 ? (
        <>
          <div
            role="group"
            aria-label={roles.tabsLabel}
            className={cn(
              "inline-flex w-fit gap-0.5 rounded-[9px] border border-line-strong p-[3px]",
              PANEL,
            )}
          >
            {(
              [
                ["active", roles.tabActive, active.length],
                ["archived", roles.tabArchived, archived.length],
              ] as const
            ).map(([key, label, count]) => (
              <button
                key={key}
                type="button"
                aria-pressed={tab === key}
                onClick={() => setTab(key)}
                className={cn(
                  "h-7 rounded-[6px] px-3 text-compact font-medium text-muted-foreground hover:bg-state-hover",
                  tab === key &&
                    "bg-brand-subtle font-semibold text-link hover:bg-brand-subtle",
                  FOCUS,
                )}
              >
                {label} {count}
              </button>
            ))}
          </div>

          {shown.length === 0 ? (
            <p
              className={cn(
                "m-0 rounded-[12px] border border-dashed border-line-strong px-6 py-8 text-center text-compact text-meta-foreground",
                PANEL,
              )}
            >
              {tab === "archived" ? roles.emptyArchived : roles.emptyTitle}
            </p>
          ) : (
            <div className={cn("rounded-[12px] border border-line", PANEL)}>
              <div className={cn(CUSTOM_ROW, HEAD)}>
                <span>{roles.columns.role}</span>
                <span>{roles.columns.base}</span>
                <span>{roles.columns.diff}</span>
                <span>{roles.columns.reach}</span>
                <span>
                  {archivable || frozen ? copy.archive.actionsColumn : ""}
                </span>
              </div>
              <ul
                aria-label={roles.customHeading}
                className="m-0 list-none p-0"
              >
                {shown.map((role, index) => (
                  <CustomRow
                    key={role.id}
                    copy={copy}
                    role={role}
                    first={index === 0}
                    onView={() => setViewed({ kind: "custom", role })}
                    href={(creatable ?? (frozen ? editing : null))?.roleHref(
                      role.id,
                    )}
                    onNavigate={onNavigate}
                    frozen={frozen}
                    usageHref={creatable?.usageHref?.(role.id)}
                    onArchive={
                      archivable?.onArchive
                        ? () => {
                            setArchivedNotice(null);
                            setArchiving(role);
                          }
                        : undefined
                    }
                  />
                ))}
              </ul>
            </div>
          )}

          <p className={NOTE}>
            <Info aria-hidden="true" />
            {tab === "archived" ? (
              <span>{roles.noteArchived}</span>
            ) : frozen ? (
              <span>{roles.frozen.note}</span>
            ) : (
              <span>
                {roles.noteActive}
                <b className="font-semibold text-foreground">
                  {roles.noteActiveStrong}
                </b>
                {roles.noteActiveEnd}
              </span>
            )}
          </p>
        </>
      ) : null}

      <PermissionSheet
        copy={copy}
        viewed={viewed}
        catalog={ready?.catalog ?? []}
        words={words}
        inWorkspaces={inWorkspaces}
        onClose={() => setViewed(null)}
      />

      {archivable?.onArchive && ready ? (
        <RoleArchiveDialog
          copy={copy}
          role={archiving}
          roles={ready.roles}
          catalog={ready.catalog}
          onClose={() => setArchiving(null)}
          onArchive={archivable.onArchive}
          onArchived={(role, target) => {
            setArchiving(null);
            setArchivedNotice(
              target === null
                ? fillCopy(copy.archive.doneEmpty, { role: role.name })
                : pluralCopy(
                    {
                      one: copy.archive.done_one,
                      other: copy.archive.done_other,
                    },
                    role.memberCount,
                    { role: role.name, target },
                  ),
            );
          }}
        />
      ) : null}

      {archivedNotice ? (
        <Toast>
          {archivedNotice}
          <button
            type="button"
            onClick={() => {
              setTab("archived");
              setArchivedNotice(null);
            }}
            className={cn(
              "ml-2 border-0 bg-transparent p-0 font-semibold text-inverse-foreground underline",
              FOCUS,
            )}
          >
            {copy.archive.viewArchived}
          </button>
        </Toast>
      ) : null}
    </AccountAdminFrame>
  );
}

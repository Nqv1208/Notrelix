import * as React from "react";
import {
  Check,
  ChevronRight,
  Inbox,
  Pin,
  Plus,
  Search,
  Settings2,
  ShieldCheck,
  UserRound,
} from "lucide-react";
import {
  cn,
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuLabel,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
  NotrelixLogoMark,
} from "@notrelix/ui-web";

import type { MarkToneId } from "../../core/model/navigation";
import type { NotrelixSystemRailCopy } from "./notrelix-system-rail.copy";
import { IdentityMark } from "./shell-link";
import { formatCopy, MARK_TONE_CLASS, type ShellUser } from "./shell-models";

/**
 * hidden: not rendered. overlay: over the layout with a scrim (`nav=hien-de`).
 * pinned: in flow, pushes the layout (`nav=hien-day`). drawer: narrow
 * screens, a row of the workspaces (and Add) at the top of the navigation
 * drawer, which owns focus and dismissal.
 */
export type SystemRailPresentation = "hidden" | "overlay" | "pinned" | "drawer";

export interface SystemRailWorkspace {
  readonly id: string;
  readonly name: string;
  /** Label under the mark; the full `name` stays the accessible name. */
  readonly shortName: string;
  readonly initials: string;
  /** Mark tone (WX-DEC-014); identity only, never status. */
  readonly tone: MarkToneId;
  /** The member is a workspace guest here. */
  readonly isGuest: boolean;
  /** Unread notifications; `null` when unknown (no badge, never "0"). */
  readonly unread: number | null;
  readonly current: boolean;
}

/** One Account of the person in the account switcher (Acc-Switcher). */
export interface SystemRailAccount {
  readonly id: string;
  readonly name: string;
  readonly initials: string;
  /** Mark tone; identity only, never status. */
  readonly tone: MarkToneId;
  /** The person's role there, already in words ("Owner · Suspended" when the Account is unavailable). */
  readonly meta: string;
  /** The Account in use: marked, and choosing it does nothing. */
  readonly current: boolean;
}

export interface SystemRailAccountSwitcher {
  readonly accounts: readonly SystemRailAccount[];
  readonly onSwitch: (accountId: string) => void;
  readonly onOpenAll: () => void;
}

export interface NotrelixSystemRailSurfaceProps {
  readonly copy: NotrelixSystemRailCopy;
  readonly presentation: SystemRailPresentation;
  readonly workspaces: readonly SystemRailWorkspace[];
  readonly user: ShellUser | null;
  /** False until an all-workspace inbox exists; the entry is then disabled. */
  readonly allInboxAvailable: boolean;
  readonly allInboxUnread: number | null;
  readonly onSwitchWorkspace: (workspaceId: string) => void;
  readonly onCreateWorkspace: () => void;
  /**
   * The signed-in person's pending invitations (an entry that opens its own flyout), shown after
   * "Add". The flyout carries `data-rail-flyout`, so focus moving into it does not close an
   * overlay rail.
   */
  readonly invitationsEntry?: React.ReactNode;
  readonly onOpenAllInbox: () => void;
  /**
   * Cross-workspace search. Omitted until a producer exists: the entry is
   * then disabled with the visible reason (never a current-workspace search
   * under the "all workspaces" title).
   */
  readonly onOpenGlobalSearch?: () => void;
  readonly onOpenAccount: () => void;
  /** Given only to an Account Owner or Admin. */
  readonly adminEntry?: {
    readonly accountName: string;
    readonly onOpen: () => void;
  } | null;
  /** Given only to a person in two or more Accounts: a single Account has no switcher. */
  readonly accountSwitcher?: SystemRailAccountSwitcher | null;
  readonly onTogglePinned: () => void;
  readonly onClose: () => void;
}

const BADGE_CAP = 99;

function hasUnread(count: number | null): count is number {
  return count !== null && count > 0;
}

function withUnread(
  label: string,
  count: number | null,
  copy: NotrelixSystemRailCopy,
): string {
  return hasUnread(count)
    ? `${label}, ${formatCopy(copy.unread, { count })}`
    : label;
}

export function UnreadBadge({ count }: { readonly count: number | null }) {
  if (!hasUnread(count)) return null;
  return (
    <span
      aria-hidden="true"
      data-slot="system-rail-badge"
      className="absolute top-0.5 right-2 flex h-4 min-w-4 items-center justify-center rounded-full bg-rail-badge px-[3px] text-mark-sm text-rail-badge-foreground tabular-nums"
    >
      {count > BADGE_CAP ? `${BADGE_CAP}+` : count}
    </span>
  );
}

/**
 * One 64 px rail entry (Final-Space `.app`): a 20 px icon or 40 px mark above
 * a 10.5 px label, 7 px above and 6 px below, 3 px between.
 */
const RAIL_ITEM_CLASS =
  "relative flex w-16 flex-col items-center gap-0.75 rounded-[10px] pt-1.75 pb-1.5 text-rail-label text-rail-foreground outline-none focus-visible:focus-ring [&_svg]:size-5 [&_svg]:stroke-[1.8] in-data-[presentation=drawer]:h-13 in-data-[presentation=drawer]:w-19 in-data-[presentation=drawer]:justify-center in-data-[presentation=drawer]:rounded-none in-data-[presentation=drawer]:p-0";
/** The mark above a rail label: 40 px in the rail, 44 px (a touch target) in the phone drawer. */
export const RAIL_MARK_SIZE_CLASS =
  "size-10 in-data-[presentation=drawer]:size-11";
const SETTINGS_ITEM_CLASS =
  "flex items-start gap-2.5 rounded-[8px] px-2.5 py-2 text-nav text-foreground focus:bg-state-hover data-[highlighted]:bg-state-hover [&>svg]:mt-0.5 [&>svg]:size-4 [&>svg]:flex-none [&>svg]:text-muted-foreground";
const SETTINGS_NOTE_CLASS =
  "block text-xs leading-[1.35] font-normal text-meta-foreground";

export const RAIL_ACTION_CLASS = `${RAIL_ITEM_CLASS} hover:bg-rail-hover hover:text-rail-active-foreground`;

export function RailLabel({
  children,
}: {
  readonly children: React.ReactNode;
}) {
  // The phone drawer is the Mobile canvas rail: marks only, the names stay for assistive technology.
  return (
    <span className="block max-w-full truncate in-data-[presentation=drawer]:sr-only">
      {children}
    </span>
  );
}

/**
 * The Notrelix system rail (Final-Space `nav=hien-de` / `nav=hien-day`):
 * the member's workspaces, account-level inbox and search, and settings.
 * Entries without a producer yet (all-workspace inbox and search) keep the
 * active look of the design but do nothing; their reason is the tooltip and
 * the accessible description.
 * It always renders on the dark rail roles (`--rail-*`) in every appearance.
 * Overlay sits at `z-sticky` (below dialogs) with a scrim; Escape, the
 * scrim, focus leaving the rail and the current workspace call `onClose`,
 * and focus moves to the current workspace on open.
 */
export function NotrelixSystemRailSurface({
  copy,
  presentation,
  workspaces,
  user,
  allInboxAvailable,
  allInboxUnread,
  onSwitchWorkspace,
  onCreateWorkspace,
  invitationsEntry,
  onOpenAllInbox,
  onOpenGlobalSearch,
  onOpenAccount,
  adminEntry,
  accountSwitcher,
  onTogglePinned,
  onClose,
}: NotrelixSystemRailSurfaceProps) {
  const overlay = presentation === "overlay";
  const drawer = presentation === "drawer";
  const navRef = React.useRef<HTMLElement>(null);
  const reasonId = React.useId();
  const searchReasonId = React.useId();
  const globalSearchAvailable = onOpenGlobalSearch !== undefined;

  React.useEffect(() => {
    if (!overlay) return;
    const target =
      navRef.current?.querySelector<HTMLElement>('[aria-current="page"]') ??
      navRef.current?.querySelector<HTMLElement>("button:not([disabled])");
    target?.focus();
  }, [overlay]);

  if (presentation === "hidden") return null;

  const nav = (
    <nav
      ref={navRef}
      aria-label={copy.label}
      data-presentation={presentation}
      // Overlay only: clicks on the rail background keep focus on the nav,
      // so only focus leaving the rail (Tab past the last entry) closes it.
      tabIndex={overlay ? -1 : undefined}
      onKeyDown={(event) => {
        if (overlay && event.key === "Escape") {
          event.stopPropagation();
          onClose();
        }
      }}
      onBlur={(event) => {
        if (!overlay) return;
        const next = event.relatedTarget;
        if (next instanceof Node && navRef.current?.contains(next)) return;
        // A flyout opened from the rail (the invitations list) lives in a portal.
        if (next instanceof Element && next.closest("[data-rail-flyout]"))
          return;
        onClose();
      }}
      className={cn(
        // The app focus ring is < 3:1 on the dark rail in light and high
        // contrast: scope the rail's own ring for every focus-ring below.
        "flex gap-1 bg-rail text-rail-foreground outline-none [--focus-ring:var(--rail-focus-ring)]",
        drawer
          ? "w-19 shrink-0 flex-col items-center gap-2.5 overflow-y-auto pt-[calc(var(--safe-top)+13px)] pb-[calc(var(--safe-bottom)+12px)] [scrollbar-width:none] [&::-webkit-scrollbar]:hidden"
          : "w-19 shrink-0 flex-col items-center overflow-y-auto py-3 [scrollbar-width:none] [&::-webkit-scrollbar]:hidden",
        overlay &&
          "fixed inset-y-0 left-0 z-sticky shadow-modal motion-safe:animate-in motion-safe:slide-in-from-left motion-safe:duration-180 motion-safe:ease-out",
        presentation === "pinned" && "relative h-full",
      )}
    >
      {drawer ? null : (
        <NotrelixLogoMark
          role="img"
          aria-label={copy.logo}
          className="mb-3 size-8.5"
        />
      )}

      {workspaces.map((workspace) => {
        const name = workspace.isGuest
          ? `${workspace.name} ${copy.guest}`
          : workspace.name;
        return (
          <button
            key={workspace.id}
            type="button"
            aria-label={withUnread(name, workspace.unread, copy)}
            aria-current={workspace.current ? "page" : undefined}
            title={name}
            onClick={() => {
              if (!workspace.current) onSwitchWorkspace(workspace.id);
              else if (overlay) onClose();
            }}
            className={cn(
              RAIL_ACTION_CLASS,
              workspace.current && "text-rail-active-foreground",
            )}
          >
            <span
              aria-hidden="true"
              className={cn(
                "flex items-center justify-center rounded-[11px] text-mark-lg in-data-[presentation=drawer]:rounded-[13px]",
                RAIL_MARK_SIZE_CLASS,
                MARK_TONE_CLASS[workspace.tone],
                workspace.current &&
                  "ring-2 ring-rail-active-foreground ring-offset-2 ring-offset-rail",
              )}
            >
              {workspace.initials}
            </span>
            <RailLabel>{workspace.shortName}</RailLabel>
            <UnreadBadge count={workspace.unread} />
          </button>
        );
      })}

      <button
        type="button"
        title={copy.create.title}
        onClick={onCreateWorkspace}
        className={RAIL_ACTION_CLASS}
      >
        <span
          aria-hidden="true"
          className="flex h-8.5 w-10 items-center justify-center rounded-[9px] border-[1.5px] border-dashed border-rail-outline text-rail-foreground in-data-[presentation=drawer]:size-11 in-data-[presentation=drawer]:rounded-full"
        >
          <Plus />
        </span>
        <RailLabel>{copy.create.label}</RailLabel>
      </button>

      {invitationsEntry}

      {drawer ? null : (
        <>
          <span
            aria-hidden="true"
            className="my-1.5 h-px w-9 bg-rail-separator"
          />

          {/* No producer yet: the entry keeps the design's look, does nothing
              and explains why through its tooltip and description. */}
          <button
            type="button"
            title={
              allInboxAvailable
                ? copy.allInbox.title
                : `${copy.allInbox.title}. ${copy.allInbox.unavailable}`
            }
            aria-label={
              allInboxAvailable
                ? withUnread(copy.allInbox.label, allInboxUnread, copy)
                : copy.allInbox.label
            }
            aria-disabled={allInboxAvailable ? undefined : true}
            aria-describedby={allInboxAvailable ? undefined : reasonId}
            onClick={allInboxAvailable ? onOpenAllInbox : undefined}
            className={allInboxAvailable ? RAIL_ACTION_CLASS : RAIL_ITEM_CLASS}
          >
            <Inbox aria-hidden="true" />
            <RailLabel>{copy.allInbox.label}</RailLabel>
            {allInboxAvailable ? <UnreadBadge count={allInboxUnread} /> : null}
            {allInboxAvailable ? null : (
              <span id={reasonId} className="sr-only">
                {copy.allInbox.unavailable}
              </span>
            )}
          </button>

          <button
            type="button"
            title={
              globalSearchAvailable
                ? copy.search.title
                : `${copy.search.title}. ${copy.search.unavailable}`
            }
            aria-label={copy.search.label}
            aria-disabled={globalSearchAvailable ? undefined : true}
            aria-describedby={
              globalSearchAvailable ? undefined : searchReasonId
            }
            onClick={onOpenGlobalSearch}
            className={
              globalSearchAvailable ? RAIL_ACTION_CLASS : RAIL_ITEM_CLASS
            }
          >
            <Search aria-hidden="true" />
            <RailLabel>{copy.search.label}</RailLabel>
            {globalSearchAvailable ? null : (
              <span id={searchReasonId} className="sr-only">
                {copy.search.unavailable}
              </span>
            )}
          </button>

          {/* The pin control sits in the free space above Settings so every
              entry keeps the design's position. */}
          <div className="flex flex-1 flex-col justify-end">
            <button
              type="button"
              aria-label={copy.pin.label}
              aria-pressed={presentation === "pinned"}
              title={copy.pin.label}
              onClick={onTogglePinned}
              className="flex size-8 items-center justify-center rounded-lg text-rail-foreground outline-none hover:bg-rail-hover hover:text-rail-active-foreground focus-visible:focus-ring aria-pressed:bg-rail-hover aria-pressed:text-rail-active-foreground [&_svg]:size-4"
            >
              <Pin aria-hidden="true" />
            </button>
          </div>

          <DropdownMenu>
            <DropdownMenuTrigger asChild>
              <button
                type="button"
                title={copy.settings.title}
                className={RAIL_ACTION_CLASS}
              >
                <Settings2 aria-hidden="true" />
                <RailLabel>{copy.settings.label}</RailLabel>
              </button>
            </DropdownMenuTrigger>
            <DropdownMenuContent
              side="right"
              align="end"
              sideOffset={10}
              data-rail-flyout=""
              aria-label={copy.settings.menu}
              // Escape closes this menu, not the overlay rail it opened from.
              onKeyDown={(event) => {
                if (event.key === "Escape") event.stopPropagation();
              }}
              className="flex w-[352px] max-w-[calc(100vw-6rem)] flex-col gap-0.5 rounded-[12px] border border-line-strong p-1.5 shadow-modal"
            >
              <DropdownMenuLabel className="px-2.5 pt-1.5 pb-1 text-xs font-semibold text-meta-foreground">
                {copy.settings.menu}
              </DropdownMenuLabel>
              <DropdownMenuItem
                onSelect={onOpenAccount}
                className={SETTINGS_ITEM_CLASS}
              >
                <UserRound aria-hidden="true" />
                <span className="flex min-w-0 flex-col">
                  <b className="font-semibold">{copy.settings.account}</b>
                  <small className={SETTINGS_NOTE_CLASS}>
                    {copy.settings.accountNote}
                  </small>
                </span>
              </DropdownMenuItem>
              {accountSwitcher ? (
                <>
                  <DropdownMenuSeparator className="mx-0.5 my-1 bg-line" />
                  <DropdownMenuLabel className="px-2.5 pt-1.5 pb-1 text-xs font-semibold text-meta-foreground">
                    {copy.settings.accounts}
                  </DropdownMenuLabel>
                  <div role="group" aria-label={copy.settings.accountsMenu}>
                    {accountSwitcher.accounts.map((account) => (
                      <DropdownMenuItem
                        key={account.id}
                        aria-current={account.current ? "true" : undefined}
                        aria-label={
                          account.current
                            ? formatCopy(copy.settings.accountInUse, {
                                name: account.name,
                              })
                            : undefined
                        }
                        onSelect={() => accountSwitcher.onSwitch(account.id)}
                        className={cn(SETTINGS_ITEM_CLASS, "items-center")}
                      >
                        <span
                          aria-hidden="true"
                          className={cn(
                            "flex size-8 flex-none items-center justify-center rounded-[9px] text-mark-sm font-bold",
                            MARK_TONE_CLASS[account.tone],
                          )}
                        >
                          {account.initials}
                        </span>
                        <span className="flex min-w-0 flex-1 flex-col">
                          <b className="truncate font-semibold">
                            {account.name}
                          </b>
                          <small className={SETTINGS_NOTE_CLASS}>
                            {account.meta}
                          </small>
                        </span>
                        {account.current ? <Check aria-hidden="true" /> : null}
                      </DropdownMenuItem>
                    ))}
                  </div>
                  <DropdownMenuItem
                    onSelect={accountSwitcher.onOpenAll}
                    className={SETTINGS_ITEM_CLASS}
                  >
                    <span className="min-w-0 flex-1 font-semibold">
                      {copy.settings.accountsAll}
                    </span>
                    <ChevronRight aria-hidden="true" />
                  </DropdownMenuItem>
                </>
              ) : null}
              {adminEntry ? (
                <>
                  <DropdownMenuSeparator className="mx-0.5 my-1 bg-line" />
                  <DropdownMenuLabel className="px-2.5 pt-1.5 pb-1 text-xs font-semibold text-meta-foreground">
                    {copy.settings.admin}
                  </DropdownMenuLabel>
                  <DropdownMenuItem
                    onSelect={adminEntry.onOpen}
                    className={SETTINGS_ITEM_CLASS}
                  >
                    <ShieldCheck aria-hidden="true" />
                    <span className="flex min-w-0 flex-1 flex-col">
                      <b className="font-semibold">{copy.settings.adminItem}</b>
                      <small className={SETTINGS_NOTE_CLASS}>
                        {formatCopy(copy.settings.adminNote, {
                          account: adminEntry.accountName,
                        })}
                      </small>
                    </span>
                    <ChevronRight aria-hidden="true" />
                  </DropdownMenuItem>
                </>
              ) : null}
            </DropdownMenuContent>
          </DropdownMenu>

          {user ? (
            <span
              role="img"
              aria-label={formatCopy(copy.user, { name: user.name })}
              title={user.name}
              className="mt-1.5"
            >
              <IdentityMark
                name={user.name}
                tone={user.identity}
                imageUrl={user.avatarUrl}
                shape="round"
                className="text-rail-label font-bold"
              />
            </span>
          ) : null}
        </>
      )}
    </nav>
  );

  // One tree shape for every presentation (scrim slot first, nav second):
  // switching overlay ↔ pinned keeps the nav mounted and its focus.
  return (
    <>
      {overlay ? (
        <div
          aria-hidden="true"
          data-slot="system-rail-scrim"
          onClick={onClose}
          className="fixed inset-0 z-sticky bg-rail-scrim motion-safe:animate-in motion-safe:fade-in-0 motion-safe:duration-180"
        />
      ) : null}
      {nav}
    </>
  );
}

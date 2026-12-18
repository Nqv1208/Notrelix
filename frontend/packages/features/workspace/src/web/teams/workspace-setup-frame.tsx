import * as React from "react";
import { cn } from "@notrelix/ui-web";
import { markToneFor, type MarkToneId } from "../../core/model/navigation";
import { IdentityMark } from "../shell/shell-link";
import type { IdentityTone } from "../../core/model/navigation";
import { IDENTITY_MARK_CLASS } from "../shell/shell-models";
import { teamInitials } from "./workspace-teams-models";
import { isPlainClick } from "../shell/shell-models";
import { FOCUS, Glyph, type GlyphName } from "../spaces/space-page-parts";
import type { WorkspaceTeamsCopy } from "./workspace-teams.copy";

/**
 * The shared frame of "Thiết lập workspace" (Final-Teams): the head with the
 * workspace mark, the left menu of the setup sections and the content beside
 * it. Teams and Sharing and security use it today; the pages of General,
 * Members, Plans and billing and Integrations take it over as they are built.
 */

export type SetupSection =
  | "general"
  | "members"
  | "teams"
  | "departments"
  | "access"
  | "sharing"
  | "roles"
  | "tokens"
  | "integrations"
  | "automations"
  | "audit"
  | "billing";

export interface SetupFrameLink {
  readonly href: string;
  readonly onNavigate: () => void;
}

export interface SetupFrameProps {
  readonly workspaceName: string;
  readonly workspaceId: string;
  readonly active: SetupSection;
  /** Counts beside the sections; `null` leaves a count out. */
  readonly counts: Partial<Record<SetupSection, number | null>>;
  /**
   * On a phone only the read-only subset of the console (members and the audit log) is offered; the other
   * sections stay in the menu from tablet width up (owner decision 2026-12-11, AD-1). The open section is always shown.
   */
  readonly mobileSubset?: boolean;
  /**
   * Where each section lives; `null` = no page yet, drawn inert. `automations`, `roles`, `tokens` and `audit` are for owners
   * and admins only, so a frame without them leaves the section out of the menu.
   */
  readonly links: Record<
    Exclude<SetupSection, "automations" | "roles" | "tokens" | "audit">,
    SetupFrameLink | null
  > & {
    readonly automations?: SetupFrameLink | null;
    readonly roles?: SetupFrameLink | null;
    readonly tokens?: SetupFrameLink | null;
    readonly audit?: SetupFrameLink | null;
  };
}

const ICONS: Record<SetupSection, GlyphName> = {
  general: "gear",
  members: "person",
  teams: "team",
  departments: "grid",
  access: "shieldCheck",
  sharing: "shield",
  roles: "member",
  tokens: "lock",
  integrations: "plug",
  automations: "bolt",
  audit: "docLines",
  billing: "card",
};

const GROUPS: readonly (readonly SetupSection[])[] = [
  ["general", "members", "teams", "departments", "access"],
  [
    "sharing",
    "roles",
    "tokens",
    "integrations",
    "automations",
    "audit",
    "billing",
  ],
];

/** What a phone keeps of the console (members and the audit log, read-only). */
const MOBILE_SECTIONS: ReadonlySet<string> = new Set(["members", "audit"]);

export function WorkspaceSetupFrame({
  copy,
  frame,
  hideNav = false,
  title,
  only,
  children,
}: {
  copy: WorkspaceTeamsCopy;
  frame: SetupFrameProps;
  /** A member who cannot manage the workspace sees the page without the menu. */
  hideNav?: boolean;
  /** Replaces the page title (a member sees "Tích hợp của workspace"). */
  title?: string;
  /** Shows only this section in the menu (a member sees the one page they may open). */
  only?: SetupSection;
  children: React.ReactNode;
}) {
  const markTone: MarkToneId = markToneFor(frame.workspaceId);
  const navRef = React.useRef<HTMLElement>(null);
  // Phone: the menu scrolls sideways, so the open section is brought into view (replace with ScrollTabs).
  React.useEffect(() => {
    const nav = navRef.current;
    const on = nav?.querySelector<HTMLElement>("[aria-current=page]");
    if (!nav || !on) return;
    nav.scrollLeft = on.offsetLeft - (nav.clientWidth - on.offsetWidth) / 2;
  }, [frame.active]);
  return (
    <div data-f="page" className="flex h-full min-h-0 flex-col">
      <header
        data-f="head"
        className="border-b border-line px-7 pt-[18px] pb-4 max-md:px-4 max-md:pt-3 max-md:pb-3"
      >
        <div className="flex items-center gap-3.5">
          <IdentityMark
            name={frame.workspaceName}
            markTone={markTone}
            className="size-10 rounded-[11px] text-body max-md:hidden"
          />
          <div className="flex flex-col">
            <small className="text-crumb leading-[1.45] text-meta-foreground">
              {frame.workspaceName}
            </small>
            <h1 className="m-0 text-list-title text-foreground">
              {title ?? copy.setup.title}
            </h1>
          </div>
        </div>
      </header>
      <div
        data-f="body"
        className="flex min-h-0 flex-1 overflow-hidden max-md:flex-col"
      >
        {hideNav ? null : (
          <nav
            ref={navRef}
            data-f="snav"
            aria-label={copy.setup.label}
            className={cn(
              "box-border flex w-[212px] shrink-0 flex-col gap-0.5 border-r border-line px-3 py-4 max-md:w-full max-md:flex-row max-md:overflow-x-auto max-md:border-r-0 max-md:border-b max-md:px-4 max-md:py-2",
              // A one-item menu is only a chip repeating the page title: not drawn on a phone.
              only && "max-md:hidden",
            )}
          >
            {GROUPS.map((all, index) => {
              const group = only
                ? all.filter((section) => section === only)
                : all;
              if (group.length === 0) return null;
              return (
                <React.Fragment key={index}>
                  {index > 0 && !only ? (
                    <div
                      data-f="sn-sep"
                      className="mx-1.5 my-2 h-px bg-line max-md:hidden"
                      role="separator"
                    />
                  ) : null}
                  {group.map((section) => {
                    const link = frame.links[section];
                    if (link === undefined) return null;
                    const on = section === frame.active;
                    const count = frame.counts[section];
                    const className = cn(
                      "flex h-[34px] items-center gap-[9px] rounded-[7px] px-2.5 text-nav leading-[1.45] font-medium text-muted-foreground hover:bg-state-hover-strong hover:text-foreground max-md:h-touch max-md:shrink-0 max-md:whitespace-nowrap",
                      on &&
                        "bg-popover font-semibold text-foreground ring-1 ring-line hover:bg-popover dark:bg-card dark:hover:bg-card",
                      FOCUS,
                      frame.mobileSubset &&
                        !on &&
                        !MOBILE_SECTIONS.has(section) &&
                        "max-md:hidden",
                    );
                    const body = (
                      <>
                        <Glyph
                          name={ICONS[section]}
                          className="size-4 max-md:hidden"
                        />
                        {copy.setup.items[section]}
                        {count !== undefined && count !== null ? (
                          <span className="ml-auto text-xs font-medium text-meta-foreground">
                            {count}
                          </span>
                        ) : null}
                      </>
                    );
                    return link ? (
                      <a
                        key={section}
                        data-f="sn"
                        href={link.href}
                        aria-current={on ? "page" : undefined}
                        onClick={(event) => {
                          if (!isPlainClick(event)) return;
                          event.preventDefault();
                          link.onNavigate();
                        }}
                        className={className}
                      >
                        {body}
                      </a>
                    ) : (
                      <span
                        key={section}
                        data-f="sn"
                        aria-disabled="true"
                        className={cn(className, "cursor-default opacity-70")}
                      >
                        {body}
                      </span>
                    );
                  })}
                </React.Fragment>
              );
            })}
          </nav>
        )}
        <div
          data-f="content"
          className="relative flex min-w-0 flex-1 flex-col gap-4 overflow-auto px-7 pt-[22px] pb-8 max-md:px-4 max-md:pt-4"
        >
          {children}
        </div>
      </div>
    </div>
  );
}

/** A Team's tile: the first letters of its name on an identity colour. */
export function TeamTile({
  name,
  tone,
  className,
}: {
  name: string;
  tone: IdentityTone;
  className?: string;
}) {
  return (
    <span
      aria-hidden="true"
      className={cn(
        "grid shrink-0 place-items-center font-bold tracking-[0.02em]",
        IDENTITY_MARK_CLASS[tone],
        className,
      )}
    >
      {teamInitials(name)}
    </span>
  );
}

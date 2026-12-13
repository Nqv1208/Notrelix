import * as React from "react";
import {
  Bell,
  ChevronLeft,
  ChevronRight,
  KeyRound,
  Mail,
  Link2,
  Building2,
  LayoutGrid,
  Palette,
  Shield,
  User,
  type LucideIcon,
} from "lucide-react";
import { cn } from "@notrelix/ui-web";
import type { AccountNavCopy } from "../nav/account-nav.copy";
import { Avatar, FOCUS } from "../shared/account-parts";

/**
 * The frame of the account pages (Final-Account): the head with the member's
 * avatar and email, the left menu of the five pages and the page beside it.
 * It is built like the frame of "Thiết lập workspace".
 */

export type AccountTab =
  | "profile"
  | "appearance"
  | "security"
  | "email"
  | "providers"
  | "notifications"
  | "tokens"
  | "workspaces"
  | "accounts";

export interface AccountFrameLink {
  readonly href: string;
  readonly onNavigate: () => void;
}

export interface AccountFrameProps {
  readonly copy: AccountNavCopy;
  readonly identity: {
    readonly name: string;
    readonly email: string;
    readonly avatarUrl: string | null;
  };
  readonly active: AccountTab;
  readonly links: Record<AccountTab, AccountFrameLink>;
  /**
   * The pages the menu offers (all five by default). A person with no workspace
   * has no workspace to open the other four in, so the page outside a workspace
   * offers "Your workspaces" alone.
   */
  readonly tabs?: readonly AccountTab[];
  /**
   * On a phone the account is a list of pages, each pushed on its own. `phoneList`
   * is true when the path is the account itself (no page chosen): the list shows
   * where the tabs would be. `listLink` is the way back to it from a page.
   */
  readonly phoneList?: boolean;
  readonly listLink?: AccountFrameLink;
  readonly children: React.ReactNode;
}

/** The icons of the desktop menu (Final-Account). The phone list has none: its rows carry a chevron only. */
const ICONS: Record<AccountTab, LucideIcon> = {
  profile: User,
  appearance: Palette,
  security: Shield,
  notifications: Bell,
  email: Mail,
  providers: Link2,
  tokens: KeyRound,
  workspaces: LayoutGrid,
  accounts: Building2,
};

const GROUPS: readonly (readonly AccountTab[])[] = [
  [
    "profile",
    "appearance",
    "security",
    "email",
    "providers",
    "notifications",
    "tokens",
  ],
  ["workspaces", "accounts"],
];

function isPlainClick(event: React.MouseEvent): boolean {
  return (
    event.button === 0 &&
    !event.metaKey &&
    !event.ctrlKey &&
    !event.shiftKey &&
    !event.altKey
  );
}

/** The pages of the phone list, in the order of the Account board (Settings, then workspaces). */
const PHONE_GROUPS: readonly (readonly AccountTab[])[] = [
  ["appearance", "notifications", "security", "email", "providers", "tokens"],
  ["workspaces", "accounts"],
];

const ROW =
  "flex min-h-[52px] items-center gap-3 px-4 text-base leading-[22px] text-foreground";

function PhoneList({
  copy,
  identity,
  links,
  tabs,
  onNavigate,
}: Pick<AccountFrameProps, "copy" | "identity" | "links" | "tabs"> & {
  onNavigate: (tab: AccountTab) => (event: React.MouseEvent) => void;
}) {
  const offered = (tab: AccountTab) => tabs === undefined || tabs.includes(tab);
  const groups = PHONE_GROUPS.map((group) => group.filter(offered)).filter(
    (group) => group.length > 0,
  );
  return (
    <div data-f="phone-list" className="flex flex-col pb-8 md:hidden">
      {offered("profile") ? (
        <div className="mx-4 mt-2 overflow-hidden rounded-[14px] bg-popover dark:bg-card">
          <a
            data-f="phone-profile"
            href={links.profile.href}
            onClick={onNavigate("profile")}
            className={cn(ROW, "min-h-[92px] gap-3 py-2", FOCUS)}
          >
            <Avatar
              name={identity.name}
              url={identity.avatarUrl}
              className="size-16 text-2xl"
            />
            <span className="flex min-w-0 flex-1 flex-col">
              <span className="truncate text-xl leading-[26px] font-semibold">
                {identity.name}
              </span>
              <span className="truncate text-sm leading-5 text-meta-foreground">
                {identity.email}
              </span>
            </span>
            <ChevronRight
              aria-hidden="true"
              className="size-[18px] shrink-0 text-meta-foreground"
            />
          </a>
        </div>
      ) : null}
      {groups.map((group, index) => (
        <React.Fragment key={index}>
          {index === 0 && groups.length > 1 ? (
            <div className="px-8 pt-5 pb-2 text-(length:--type-scale-13) leading-[18px] font-medium text-meta-foreground">
              {copy.menuSettings}
            </div>
          ) : (
            <div className="h-5" />
          )}
          <div className="mx-4 divide-y divide-line overflow-hidden rounded-[14px] bg-popover dark:bg-card">
            {group.map((tab) => (
              <a
                key={tab}
                data-f="phone-row"
                href={links[tab].href}
                onClick={onNavigate(tab)}
                className={cn(ROW, FOCUS)}
              >
                <span className="min-w-0 flex-1">{copy[tab]}</span>
                <ChevronRight
                  aria-hidden="true"
                  className="size-[18px] shrink-0 text-meta-foreground"
                />
              </a>
            ))}
          </div>
        </React.Fragment>
      ))}
    </div>
  );
}

export function AccountFrame({
  copy,
  identity,
  active,
  links,
  tabs,
  phoneList = false,
  listLink,
  children,
}: AccountFrameProps) {
  const go = (link: AccountFrameLink) => (event: React.MouseEvent) => {
    if (!isPlainClick(event)) return;
    event.preventDefault();
    link.onNavigate();
  };
  const groups = GROUPS.map((group) =>
    group.filter((tab) => tabs === undefined || tabs.includes(tab)),
  ).filter((group) => group.length > 0);
  return (
    <div data-f="page" className="relative flex h-full min-h-0 flex-col">
      <header
        data-f="head"
        className={cn(
          "border-b border-line px-7 pt-[18px] pb-4",
          // Phone: the list shows a one-line title; a pushed page has the back bar instead.
          phoneList
            ? "max-md:flex max-md:h-11 max-md:items-center max-md:border-b-0 max-md:px-4 max-md:py-0"
            : "max-md:sr-only",
        )}
      >
        <div className="flex items-center gap-3.5">
          <Avatar
            name={identity.name}
            url={identity.avatarUrl}
            className="size-10 text-nav max-md:hidden"
          />
          <div className="flex min-w-0 flex-col">
            <small className="truncate text-crumb leading-[1.45] text-meta-foreground max-md:hidden">
              {identity.name} · {identity.email}
            </small>
            <h1 className="m-0 text-account-title text-foreground max-md:text-xl max-md:leading-[26px] max-md:font-semibold">
              {copy.title}
            </h1>
          </div>
        </div>
      </header>
      {!phoneList && listLink ? (
        <a
          data-f="phone-back"
          href={listLink.href}
          onClick={go(listLink)}
          className={cn(
            "-mb-1 hidden h-11 shrink-0 items-center self-start px-3 text-base font-medium text-link max-md:flex",
            FOCUS,
          )}
        >
          <ChevronLeft aria-hidden="true" className="size-5" />
          {copy.title}
        </a>
      ) : null}
      <div
        data-f="body"
        className="flex min-h-0 flex-1 overflow-hidden max-md:flex-col"
      >
        <nav
          data-f="snav"
          aria-label={copy.label}
          className="box-border flex w-[212px] shrink-0 flex-col gap-0.5 border-r border-line px-3 py-4 max-md:hidden"
        >
          {groups.map((group, index) => (
            <React.Fragment key={index}>
              {index > 0 ? (
                <div
                  data-f="sn-sep"
                  className="mx-1.5 my-2 h-px bg-line"
                  role="separator"
                />
              ) : null}
              {group.map((tab) => {
                const Icon = ICONS[tab];
                const on = tab === active;
                return (
                  <a
                    key={tab}
                    data-f="sn"
                    href={links[tab].href}
                    aria-current={on ? "page" : undefined}
                    onClick={go(links[tab])}
                    className={cn(
                      "flex h-[34px] shrink-0 items-center gap-[9px] rounded-[7px] px-2.5 text-nav leading-[1.45] font-medium text-muted-foreground hover:bg-state-hover-strong hover:text-foreground",
                      on &&
                        "bg-popover font-semibold text-foreground ring-1 ring-line hover:bg-popover dark:bg-card dark:hover:bg-card",
                      FOCUS,
                    )}
                  >
                    <Icon
                      aria-hidden="true"
                      strokeWidth={1.8}
                      className="size-4 shrink-0 text-meta-foreground"
                    />
                    {copy[tab]}
                  </a>
                );
              })}
            </React.Fragment>
          ))}
        </nav>
        {phoneList ? (
          <div className="min-h-0 flex-1 overflow-auto md:hidden">
            <PhoneList
              copy={copy}
              identity={identity}
              links={links}
              tabs={tabs}
              onNavigate={(tab) => go(links[tab])}
            />
          </div>
        ) : null}
        <div
          data-f="content"
          className={cn(
            "flex min-w-0 flex-1 flex-col gap-4 overflow-auto px-7 pt-[22px] pb-8 max-md:px-4 max-md:pt-2",
            phoneList && "max-md:hidden",
          )}
        >
          {children}
        </div>
      </div>
    </div>
  );
}

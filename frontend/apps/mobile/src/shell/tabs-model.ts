/** The five tabs, in order, with their screen-reader names and the badge each one carries. */
export const TAB_NAMES = [
  "index",
  "my-work",
  "chat",
  "inbox",
  "space",
] as const;
export type TabName = (typeof TAB_NAMES)[number];

export interface TabSpec {
  readonly name: TabName;
  /** The route folder of the tab inside `(tabs)`; Home is a group so it keeps the path "/". */
  readonly route: string;
  readonly label: string;
  readonly href: "/" | "/my-work" | "/chat" | "/inbox" | "/space";
  /** What the badge counts, said aloud with the number. */
  readonly badgeLabel?: string;
}

export const TABS: readonly TabSpec[] = [
  { name: "index", route: "(home)", label: "Trang chủ", href: "/" },
  {
    name: "my-work",
    route: "my-work",
    label: "Việc của tôi",
    href: "/my-work",
    badgeLabel: "Việc đang mở",
  },
  {
    name: "chat",
    route: "chat",
    label: "Chat",
    href: "/chat",
    badgeLabel: "Cuộc trò chuyện chưa đọc",
  },
  {
    name: "inbox",
    route: "inbox",
    label: "Hộp thư",
    href: "/inbox",
    badgeLabel: "Hộp thư chưa đọc",
  },
  { name: "space", route: "space", label: "Space", href: "/space" },
];

export const TAB_ROOT_PATHS: readonly string[] = TABS.map((t) => t.href);

export function isTabRoot(pathname: string): boolean {
  return TAB_ROOT_PATHS.includes(pathname);
}

export function tabForPath(pathname: string): TabName | null {
  return TABS.find((t) => t.href === pathname)?.name ?? null;
}

export function hrefForTab(tab: TabName): TabSpec["href"] {
  return TABS.find((t) => t.name === tab)!.href;
}

/** Badge text for the native tab bar; undefined hides it. */
export function badgeText(
  count: number | undefined,
  max = 99,
): string | undefined {
  if (!count || count <= 0) return undefined;
  return count > max ? `${max}+` : String(count);
}

/** The shell guard: wait while the session restores, go to sign-in when signed out, otherwise show the app. */
export type ShellRoute = "bootstrap" | "sign-in" | "app";

export function routeForShell(
  status: "restoring" | "signedOut" | "signedIn",
): ShellRoute {
  return status === "restoring"
    ? "bootstrap"
    : status === "signedIn"
      ? "app"
      : "sign-in";
}

export interface BadgeSources {
  /** Open tasks assigned to the person in the active workspace. */
  readonly openWork: number | undefined;
  /** Conversations with unread messages in the active workspace. */
  readonly chatConversations: number | undefined;
  /** Unread inbox entries in the active workspace. */
  readonly inboxUnread: number | undefined;
}

/** The badge text of each tab; a tab with nothing to show has no entry. */
export function tabBadges(
  sources: BadgeSources,
): Partial<Record<TabName, string>> {
  const entries: [TabName, string | undefined][] = [
    ["my-work", badgeText(sources.openWork)],
    ["chat", badgeText(sources.chatConversations)],
    ["inbox", badgeText(sources.inboxUnread)],
  ];
  return Object.fromEntries(
    entries.filter(([, text]) => text !== undefined),
  ) as Partial<Record<TabName, string>>;
}

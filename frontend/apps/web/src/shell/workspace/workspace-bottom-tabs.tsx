import type { ComponentType, SVGProps } from "react";
import {
  House,
  Inbox,
  LayoutGrid,
  MessageSquareText,
  SquareCheckBig,
} from "lucide-react";
import type { WorkspaceDestination } from "@notrelix/features-workspace/core";
import {
  ShellLink,
  type ShellNavigation,
  type WorkspaceShellCopy,
} from "@notrelix/features-workspace/web";
import { cn, useSidebar } from "@notrelix/ui-web";

type TabId = "home" | "my-work" | "chat" | "inbox";

/** The shell sections that are tab roots: the bar shows on these and on no deeper page. */
export function bottomTabFor(
  location: WorkspaceDestination | null,
): TabId | null {
  switch (location?.section) {
    case "home":
    case "my-work":
    case "inbox":
      return location.section;
    case "chat":
      return location.channelId ? null : "chat";
    default:
      return null;
  }
}

interface WorkspaceBottomTabsProps {
  readonly copy: WorkspaceShellCopy;
  readonly navigation: ShellNavigation;
  readonly active: TabId;
  readonly counts: Readonly<
    Record<"my-work" | "chat" | "inbox", number | null | undefined>
  >;
}

const TAB_CLASS =
  "relative flex h-11 flex-1 flex-col items-center justify-center gap-0.5 rounded-lg text-xs leading-[14px] font-medium text-muted-foreground outline-none focus-visible:ring-2 focus-visible:ring-focus-ring aria-[current=page]:font-semibold aria-[current=page]:text-primary [&_svg]:size-[26px] [&_svg]:stroke-[1.8] aria-[current=page]:[&_svg]:stroke-2";

function Badge({ count }: { readonly count: number | null | undefined }) {
  if (!count || count < 1) return null;
  return (
    <i
      aria-hidden="true"
      data-slot="bottom-tab-badge"
      className="absolute top-0 left-[calc(50%+4px)] box-border h-5 min-w-5 rounded-full border-2 border-background bg-danger px-[5px] text-center text-xs leading-4 font-bold text-danger-foreground not-italic"
    >
      {count > 99 ? "99+" : count}
    </i>
  );
}

/**
 * The phone's five tabs (Mobile canvas `Home`): Home, My work, Chat, Inbox, Space. Home, My work, Chat and
 * Inbox are pages; Space opens the navigation drawer, which holds the Space tree. 49 px, plus the
 * device's bottom safe area; the tabs are 44 px tall.
 */
export function WorkspaceBottomTabs({
  copy,
  navigation,
  active,
  counts,
}: WorkspaceBottomTabsProps) {
  const { openMobile, setOpenMobile } = useSidebar();
  const pages: ReadonlyArray<{
    id: TabId;
    label: string;
    destination: WorkspaceDestination;
    Icon: ComponentType<SVGProps<SVGSVGElement>>;
  }> = [
    {
      id: "home",
      label: copy.nav.home,
      destination: { section: "home" },
      Icon: House,
    },
    {
      id: "my-work",
      label: copy.nav.myWork,
      destination: { section: "my-work" },
      Icon: SquareCheckBig,
    },
    {
      id: "chat",
      label: copy.nav.chat,
      destination: { section: "chat" },
      Icon: MessageSquareText,
    },
    {
      id: "inbox",
      label: copy.nav.inbox,
      destination: { section: "inbox" },
      Icon: Inbox,
    },
  ];

  return (
    <nav
      aria-label={copy.nav.tabs}
      data-slot="bottom-tabs"
      className="box-border flex h-[calc(49px+var(--safe-bottom))] shrink-0 border-t border-border bg-background/95 px-1 pt-1 pb-[var(--safe-bottom)] backdrop-blur-xl"
    >
      {pages.map(({ id, label, destination, Icon }) => {
        const count = id === "home" ? null : counts[id];
        return (
          <ShellLink
            key={id}
            destination={destination}
            navigation={navigation}
            aria-current={active === id ? "page" : undefined}
            aria-label={count ? `${label}, ${count}` : undefined}
            className={cn(TAB_CLASS)}
          >
            <Icon aria-hidden="true" />
            <span>{label}</span>
            <Badge count={count} />
          </ShellLink>
        );
      })}
      <button
        type="button"
        aria-haspopup="dialog"
        aria-expanded={openMobile}
        onClick={() => setOpenMobile(true)}
        className={TAB_CLASS}
      >
        <LayoutGrid aria-hidden="true" />
        <span>{copy.nav.spaces}</span>
      </button>
    </nav>
  );
}

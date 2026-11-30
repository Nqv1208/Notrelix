import React from "react";
import { NativeTabs } from "expo-router/native-tabs";
import type { AndroidSymbol } from "expo-symbols";
import { useTheme } from "@notrelix/ui-mobile";
import { useUnreadConversations } from "../chat";
import { useInboxUnread } from "../inbox";
import { useMyWorkQuery } from "./shell-queries";
import { TABS, tabBadges, type TabName } from "./tabs-model";
import { useWorkspaces } from "./workspace-store";

const TAB_ICONS = {
  index: { sf: { default: "house", selected: "house.fill" }, md: "home" },
  "my-work": {
    sf: { default: "checkmark.circle", selected: "checkmark.circle.fill" },
    md: "check_circle",
  },
  chat: {
    sf: { default: "bubble.left", selected: "bubble.left.fill" },
    md: "chat_bubble",
  },
  inbox: { sf: { default: "tray", selected: "tray.fill" }, md: "inbox" },
  space: {
    sf: { default: "square.grid.2x2", selected: "square.grid.2x2.fill" },
    md: "grid_view",
  },
} as const satisfies Record<TabName, { sf: object; md: AndroidSymbol }>;

/** The five tabs as the platform's own tab bar, with the badge counts of the active workspace. */
export function ShellTabs(): React.ReactNode {
  const theme = useTheme();
  const { active } = useWorkspaces();
  const activeId = active?.id ?? null;
  const myWork = useMyWorkQuery(activeId);
  const chatUnread = useUnreadConversations();
  const inbox = useInboxUnread();
  const badges = tabBadges({
    openWork: myWork.data?.count,
    chatConversations: chatUnread,
    inboxUnread: inbox.current,
  });
  const c = theme.colors;
  return (
    <NativeTabs
      tintColor={c.accent}
      iconColor={{ default: c.textMuted, selected: c.accent }}
      labelStyle={{
        default: { color: c.textMuted, fontSize: 10 },
        selected: { color: c.accent, fontSize: 10 },
      }}
      backgroundColor={c.panel}
      badgeBackgroundColor={c.danger}
      badgeTextColor={c.onDanger}
    >
      {TABS.map((tab) => {
        const badge = badges[tab.name];
        return (
          <NativeTabs.Trigger
            key={tab.name}
            name={tab.route}
            {...(tab.badgeLabel ? { accessibilityLabel: tab.label } : {})}
          >
            <NativeTabs.Trigger.Label>{tab.label}</NativeTabs.Trigger.Label>
            <NativeTabs.Trigger.Icon
              sf={TAB_ICONS[tab.name].sf}
              md={TAB_ICONS[tab.name].md}
            />
            {badge ? (
              <NativeTabs.Trigger.Badge>{badge}</NativeTabs.Trigger.Badge>
            ) : null}
          </NativeTabs.Trigger>
        );
      })}
    </NativeTabs>
  );
}

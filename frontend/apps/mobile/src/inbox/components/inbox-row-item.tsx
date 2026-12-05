import React from "react";
import { Pressable, View } from "react-native";
import {
  Avatar,
  Button,
  ContextMenu,
  Icon,
  SwipeableRow,
  Text,
  useTheme,
  type MenuAction,
  type SwipeAction,
} from "@notrelix/ui-mobile";
import { copy } from "../copy";
import type { InboxRow } from "../model/inbox-model";

export interface InboxRowHandlers {
  readonly onOpen: (row: InboxRow) => void;
  readonly onToggleRead: (row: InboxRow) => void;
  readonly onSnooze: (row: InboxRow) => void;
  readonly onApprove: (row: InboxRow) => void;
  readonly onRequestChanges: (row: InboxRow) => void;
}

export interface InboxRowItemProps {
  readonly row: InboxRow;
  readonly handlers: InboxRowHandlers;
  /** A write on this row is on its way. */
  readonly pending?: boolean;
}

/** The swipe and long-press actions of a row: read or unread, snooze. */
export function inboxRowActions(
  row: InboxRow,
  handlers: InboxRowHandlers,
): {
  readonly start: SwipeAction[];
  readonly end: SwipeAction[];
  readonly menu: MenuAction[];
} {
  const toggle = row.unread ? copy.actions.markRead : copy.actions.markUnread;
  return {
    start: [
      {
        key: "toggle-read",
        label: toggle,
        icon: row.unread ? "Check" : "Mail",
        tone: "accent",
        onTrigger: () => handlers.onToggleRead(row),
      },
    ],
    end: [
      {
        key: "snooze",
        label: copy.actions.snooze,
        icon: "Clock",
        tone: "warning",
        onTrigger: () => handlers.onSnooze(row),
      },
    ],
    menu: [
      {
        key: "open",
        label: copy.actions.open,
        icon: "ArrowRight",
        onPress: () => handlers.onOpen(row),
      },
      {
        key: "toggle-read",
        label: toggle,
        icon: row.unread ? "Check" : "Mail",
        onPress: () => handlers.onToggleRead(row),
      },
      {
        key: "snooze",
        label: copy.actions.snooze,
        icon: "Clock",
        onPress: () => handlers.onSnooze(row),
      },
    ],
  };
}

/** One notification: unread dot, who, the sentence, where, and the time. */
export function InboxRowItem({
  row,
  handlers,
  pending = false,
}: InboxRowItemProps): React.ReactNode {
  const theme = useTheme();
  const actions = inboxRowActions(row, handlers);
  const strongFamily = theme.text["section-heading"].fontFamily;
  const label = [
    row.unread ? copy.unreadState : null,
    row.text,
    row.context,
    row.time,
  ]
    .filter(Boolean)
    .join(", ");
  return (
    <ContextMenu title={copy.rowMore(row.text)} actions={actions.menu}>
      {(open, a11y) => (
        <SwipeableRow startActions={actions.start} endActions={actions.end}>
          <Pressable
            {...a11y}
            accessibilityRole="button"
            accessibilityLabel={label}
            accessibilityState={{ busy: pending }}
            onPress={() => handlers.onOpen(row)}
            onLongPress={open}
            style={({ pressed }) => ({
              minHeight: 72,
              flexDirection: "row",
              alignItems: "flex-start",
              gap: theme.spacing[3],
              paddingVertical: theme.spacing[3],
              paddingRight: theme.spacing[4],
              paddingLeft: theme.spacing[4] + theme.spacing[3],
              // Opaque, so the swipe actions behind it only show as the row moves.
              backgroundColor: pressed
                ? theme.colors.hover
                : theme.colors.raised,
              opacity: pending ? 0.6 : 1,
            })}
          >
            {row.unread ? (
              <View
                accessibilityElementsHidden
                importantForAccessibility="no-hide-descendants"
                style={{
                  position: "absolute",
                  left: theme.spacing[3],
                  top: 30,
                  width: 8,
                  height: 8,
                  borderRadius: 4,
                  backgroundColor: theme.colors.accent,
                }}
              />
            ) : null}
            {row.actorName ? (
              <Avatar name={row.actorName} size={40} />
            ) : (
              <View
                style={{
                  width: 40,
                  height: 40,
                  borderRadius: 11,
                  alignItems: "center",
                  justifyContent: "center",
                  backgroundColor:
                    row.mark === "overdue"
                      ? theme.colors.dangerSoft
                      : theme.colors.subtle,
                }}
              >
                <Icon
                  name={row.mark === "overdue" ? "Clock" : "Bell"}
                  size={22}
                  tone={row.mark === "overdue" ? "danger" : "muted"}
                />
              </View>
            )}
            <View style={{ flex: 1, gap: 3 }}>
              <Text variant="body" tone={row.unread ? "default" : "muted"}>
                {row.segments.map((segment, index) =>
                  segment.strong ? (
                    <Text
                      key={index}
                      variant="body"
                      tone={row.unread ? "default" : "muted"}
                      style={{ fontFamily: strongFamily }}
                    >
                      {segment.text}
                    </Text>
                  ) : (
                    segment.text
                  ),
                )}
              </Text>
              {row.context ? (
                <Text variant="metadata" tone="muted" numberOfLines={1}>
                  {row.context}
                </Text>
              ) : null}
              {row.pendingApproval ? (
                <View
                  style={{
                    flexDirection: "row",
                    gap: theme.spacing[2],
                    marginTop: theme.spacing[2],
                  }}
                >
                  <View style={{ flex: 1 }}>
                    <Button
                      title={copy.actions.approve}
                      size="md"
                      disabled={pending}
                      onPress={() => handlers.onApprove(row)}
                    />
                  </View>
                  <View style={{ flex: 1 }}>
                    <Button
                      title={copy.actions.requestChanges}
                      size="md"
                      variant="secondary"
                      disabled={pending}
                      onPress={() => handlers.onRequestChanges(row)}
                    />
                  </View>
                </View>
              ) : null}
            </View>
            <Text variant="metadata" tone="muted" style={{ marginTop: 1 }}>
              {row.time}
            </Text>
          </Pressable>
        </SwipeableRow>
      )}
    </ContextMenu>
  );
}

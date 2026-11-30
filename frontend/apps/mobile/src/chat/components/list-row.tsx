import React from "react";
import { Pressable, View } from "react-native";
import { Badge, Text, useTheme } from "@notrelix/ui-mobile";
import { copy } from "../copy";
import type { ChatListRow } from "../model/list-model";
import { ChatAvatar } from "./chat-avatar";

export const LIST_AVATAR = 48;

export function ChatListRowItem({
  row,
  onPress,
}: {
  readonly row: ChatListRow;
  readonly onPress: (row: ChatListRow) => void;
}): React.ReactNode {
  const theme = useTheme();
  const unread = row.unread > 0;
  const label = [
    row.kind === "channel" ? `Kênh ${row.name}` : row.name,
    unread ? copy.list.unreadCount(row.unread) : null,
    row.mentions > 0 ? copy.list.mentionLabel(row.mentions) : null,
    row.muted ? copy.list.muted : null,
    row.subtitle || null,
  ]
    .filter(Boolean)
    .join(". ");
  return (
    <Pressable
      accessibilityRole="button"
      accessibilityLabel={label}
      onPress={() => onPress(row)}
      style={({ pressed }) => ({
        minHeight: 72,
        flexDirection: "row",
        alignItems: "center",
        gap: theme.spacing[3],
        paddingHorizontal: theme.spacing[4],
        paddingVertical: theme.spacing[2],
        backgroundColor: pressed ? theme.colors.hover : "transparent",
      })}
    >
      <ChatAvatar
        name={row.name}
        size={LIST_AVATAR}
        tile={row.kind === "channel"}
      />
      <View
        style={{
          flex: 1,
          minHeight: 56,
          justifyContent: "center",
          borderBottomWidth: theme.borderWidth.hairline,
          borderBottomColor: theme.colors.line,
        }}
      >
        <View
          style={{
            flexDirection: "row",
            alignItems: "center",
            gap: theme.spacing[2],
          }}
        >
          <Text
            variant="subheading"
            numberOfLines={1}
            style={{
              flex: 1,
              fontFamily: unread
                ? theme.text["card-title"].fontFamily
                : undefined,
            }}
          >
            {row.name}
          </Text>
          {row.time ? (
            <Text variant="metadata" tone={unread ? "accent" : "muted"}>
              {row.time}
            </Text>
          ) : null}
        </View>
        <View
          style={{
            flexDirection: "row",
            alignItems: "center",
            gap: theme.spacing[2],
          }}
        >
          <Text
            variant="body"
            tone="muted"
            numberOfLines={1}
            style={{ flex: 1, minHeight: 20 }}
          >
            {row.subtitle}
          </Text>
          {unread ? (
            <Badge
              count={row.unread}
              tone={row.muted ? "neutral" : "accent"}
              label={copy.sections.unread}
            />
          ) : null}
        </View>
      </View>
    </Pressable>
  );
}

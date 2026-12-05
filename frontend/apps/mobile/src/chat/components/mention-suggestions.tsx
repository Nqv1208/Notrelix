import React from "react";
import { Pressable, View } from "react-native";
import { Text, useTheme } from "@notrelix/ui-mobile";
import { copy } from "../copy";
import type { MentionSuggestion } from "../model/composer-model";
import { ChatAvatar } from "./chat-avatar";

/** The people matching what is typed after "@", above the field: name and title, the first one highlighted. */
export function MentionSuggestions({
  suggestions,
  onPick,
}: {
  readonly suggestions: readonly MentionSuggestion[];
  readonly onPick: (person: MentionSuggestion["person"]) => void;
}): React.ReactNode {
  const theme = useTheme();
  if (suggestions.length === 0) return null;
  return (
    <View
      accessibilityLabel={copy.mention.title}
      style={{
        borderBottomWidth: theme.borderWidth.hairline,
        borderBottomColor: theme.colors.line,
        backgroundColor: theme.colors.raised,
      }}
    >
      <Text
        variant="label"
        tone="muted"
        accessibilityRole="header"
        style={{
          paddingHorizontal: theme.spacing[4],
          paddingTop: theme.spacing[3],
          paddingBottom: theme.spacing[1],
        }}
      >
        {copy.mention.title}
      </Text>
      {suggestions.map((entry, index) => (
        <Pressable
          key={entry.person.userId}
          accessibilityRole="button"
          accessibilityLabel={
            entry.inSpace
              ? entry.person.name
              : `${entry.person.name}, ${copy.mention.notInChannel}`
          }
          onPress={() => onPick(entry.person)}
          style={({ pressed }) => ({
            minHeight: 56,
            flexDirection: "row",
            alignItems: "center",
            gap: theme.spacing[3],
            paddingHorizontal: theme.spacing[4],
            backgroundColor:
              index === 0 || pressed ? theme.colors.accentSoft : "transparent",
          })}
        >
          <ChatAvatar name={entry.person.name} size={36} />
          <View style={{ flex: 1 }}>
            <Text variant="subheading" numberOfLines={1}>
              {entry.person.name}
            </Text>
            {entry.inSpace ? (
              entry.person.jobTitle ? (
                <Text variant="metadata" tone="muted" numberOfLines={1}>
                  {entry.person.jobTitle}
                </Text>
              ) : null
            ) : (
              <Text variant="metadata" tone="warning">
                {copy.mention.notInChannel}
              </Text>
            )}
          </View>
        </Pressable>
      ))}
    </View>
  );
}

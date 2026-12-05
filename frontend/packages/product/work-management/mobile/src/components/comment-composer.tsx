import React, { useState } from "react";
import { Pressable, View } from "react-native";
import {
  Avatar,
  IconButton,
  Text,
  TextField,
  useTheme,
} from "@notrelix/ui-mobile";
import { copy } from "../copy";
import type { OutboxComment } from "../data/use-comment-composer";
import type { PersonChoice } from "../model/item-model";
import {
  activeMention,
  insertMention,
  mentionSuggestions,
  mentionedIn,
} from "../model/mentions";

export interface CommentComposerProps {
  readonly people: readonly PersonChoice[];
  readonly outbox: readonly OutboxComment[];
  readonly onSend: (body: string, mentionUserIds: readonly string[]) => void;
  readonly onRetry: (key: string) => void;
}

/** Sticky composer: a pill field, "@" to mention (suggestions grow above it), send. */
export function CommentComposer({
  people,
  outbox,
  onSend,
  onRetry,
}: CommentComposerProps): React.ReactNode {
  const theme = useTheme();
  const [text, setText] = useState("");
  const [picked, setPicked] = useState<readonly PersonChoice[]>([]);
  const token = activeMention(text);
  const suggestions = token ? mentionSuggestions(people, token.query) : [];
  const failed = outbox.filter((c) => c.status === "failed");
  const sending = outbox.filter((c) => c.status === "sending");
  const canSend = text.trim().length > 0;

  const send = () => {
    if (!canSend) return;
    onSend(text, mentionedIn(text, picked));
    setText("");
    setPicked([]);
  };

  return (
    <View
      style={{
        borderTopWidth: theme.borderWidth.hairline,
        borderTopColor: theme.colors.line,
        backgroundColor: theme.colors.canvas,
      }}
    >
      {suggestions.map((person) => (
        <Pressable
          key={person.userId}
          accessibilityRole="button"
          accessibilityLabel={`${copy.item.mention} ${person.name}`}
          onPress={() => {
            if (!token) return;
            setText(insertMention(text, token, person));
            setPicked([...picked, person]);
          }}
          style={({ pressed }) => ({
            minHeight: theme.sizes.touchTarget,
            flexDirection: "row",
            alignItems: "center",
            gap: theme.spacing[3],
            paddingHorizontal: theme.spacing[4],
            backgroundColor: pressed ? theme.colors.hover : "transparent",
          })}
        >
          <Avatar name={person.name} size={24} />
          <Text variant="body">{person.name}</Text>
        </Pressable>
      ))}
      {outbox.length > 0 ? (
        <View
          style={{
            flexDirection: "row",
            alignItems: "center",
            justifyContent: "space-between",
            minHeight: theme.sizes.touchTarget,
            paddingHorizontal: theme.spacing[4],
            backgroundColor: theme.colors.subtle,
          }}
        >
          <Text
            variant="metadata"
            tone={failed.length > 0 ? "danger" : "muted"}
          >
            {failed.length > 0
              ? copy.item.failedComments(failed.length)
              : copy.item.pendingComments(sending.length)}
          </Text>
          {failed.length > 0 ? (
            <Pressable
              accessibilityRole="button"
              accessibilityLabel={copy.actions.retry}
              hitSlop={12}
              onPress={() => failed.forEach((c) => onRetry(c.key))}
            >
              <Text variant="label" tone="accent">
                {copy.actions.retry}
              </Text>
            </Pressable>
          ) : null}
        </View>
      ) : null}
      <View
        style={{
          flexDirection: "row",
          alignItems: "flex-end",
          gap: theme.spacing[2],
          padding: theme.spacing[3],
        }}
      >
        <View style={{ flex: 1 }}>
          <TextField
            label={copy.item.composerPlaceholder}
            placeholder={copy.item.composerPlaceholder}
            value={text}
            onChangeText={setText}
            multiline
          />
        </View>
        <IconButton
          icon="AtSign"
          accessibilityLabel={copy.item.mention}
          onPress={() =>
            setText(
              text.endsWith(" ") || text === "" ? `${text}@` : `${text} @`,
            )
          }
        />
        <IconButton
          icon="Send"
          variant="accent"
          accessibilityLabel={copy.item.send}
          disabled={!canSend}
          onPress={send}
        />
      </View>
    </View>
  );
}

import React, { useEffect, useState } from "react";
import { Modal, Pressable, StyleSheet, View } from "react-native";
import { useSafeAreaInsets } from "react-native-safe-area-context";
import {
  CHAT_REACTION_PALETTE,
  type ChatMessage,
} from "@notrelix/features-chat/core";
import {
  Icon,
  Text,
  hapticSelection,
  useTheme,
  type IconName,
} from "@notrelix/ui-mobile";
import { copy } from "../copy";
import type { MessageActions } from "../model/timeline-model";
import { displayText } from "../model/timeline-model";
import { clockText } from "../model/time";
import { ChatAvatar } from "./chat-avatar";

export interface MessageActionsSheetProps {
  readonly message: ChatMessage | null;
  readonly authorName: string;
  readonly actions: MessageActions;
  readonly onClose: () => void;
  readonly onReact: (message: ChatMessage, emoji: string) => void;
  readonly onReply: (message: ChatMessage) => void;
  readonly onCopy: (message: ChatMessage) => void;
  readonly onPin: (message: ChatMessage, pinned: boolean) => void;
  readonly onEdit: (message: ChatMessage) => void;
  readonly onDelete: (message: ChatMessage) => void;
  /** The action is left out when the host cannot copy. */
  readonly canCopy: boolean;
}

interface Entry {
  readonly key: string;
  readonly label: string;
  readonly icon: IconName;
  readonly danger?: boolean;
  readonly run: () => void;
}

/**
 * The long-press menu of a message (Chat-MessageActions): the reaction bar,
 * the message itself lifted above the dimmed list, then the actions. Delete
 * asks once, in place.
 */
export function MessageActionsSheet({
  message,
  authorName,
  actions,
  onClose,
  onReact,
  onReply,
  onCopy,
  onPin,
  onEdit,
  onDelete,
  canCopy,
}: MessageActionsSheetProps): React.ReactNode {
  const theme = useTheme();
  const insets = useSafeAreaInsets();
  const [confirming, setConfirming] = useState(false);
  useEffect(() => setConfirming(false), [message?.id]);
  if (!message) return null;

  const done = (run: () => void) => () => {
    onClose();
    run();
  };
  const candidates: Array<Entry | false> = [
    actions.reply && {
      key: "reply",
      label: copy.actions.reply,
      icon: "Reply",
      run: done(() => onReply(message)),
    },
    actions.copy &&
      canCopy && {
        key: "copy",
        label: copy.actions.copy,
        icon: "Copy",
        run: done(() => onCopy(message)),
      },
    (actions.pin || actions.unpin) && {
      key: "pin",
      label: actions.unpin ? copy.actions.unpin : copy.actions.pin,
      icon: "Bookmark",
      run: done(() => onPin(message, actions.pin)),
    },
    actions.edit && {
      key: "edit",
      label: copy.actions.edit,
      icon: "Pencil",
      run: done(() => onEdit(message)),
    },
  ];
  const entries = candidates.filter((entry): entry is Entry => entry !== false);

  const mineEmoji = new Set(
    (message.reactions ?? []).filter((r) => r.reactedByMe).map((r) => r.emoji),
  );
  const card = {
    borderRadius: theme.radius.xl,
    backgroundColor: theme.colors.raised,
    borderWidth: theme.borderWidth.control,
    borderColor: theme.colors.line,
    overflow: "hidden" as const,
  };

  return (
    <Modal
      visible
      transparent
      animationType="fade"
      onRequestClose={onClose}
      statusBarTranslucent
    >
      <View
        style={{
          flex: 1,
          justifyContent: "center",
          paddingBottom: insets.bottom,
        }}
      >
        <Pressable
          accessibilityRole="button"
          accessibilityLabel={copy.common.close}
          onPress={onClose}
          style={[
            StyleSheet.absoluteFill,
            { backgroundColor: theme.colors.scrim },
          ]}
        />
        <View
          accessibilityViewIsModal
          style={{ gap: theme.spacing[3], paddingHorizontal: theme.spacing[4] }}
        >
          {actions.react ? (
            <View
              accessibilityLabel="Bày tỏ cảm xúc"
              style={[
                card,
                {
                  alignSelf: "flex-start",
                  flexDirection: "row",
                  paddingHorizontal: theme.spacing[1],
                },
              ]}
            >
              {CHAT_REACTION_PALETTE.map((emoji) => (
                <Pressable
                  key={emoji}
                  accessibilityRole="button"
                  accessibilityLabel={copy.actions.reactionLabel(emoji)}
                  accessibilityState={{ selected: mineEmoji.has(emoji) }}
                  onPress={() => {
                    hapticSelection();
                    onClose();
                    onReact(message, emoji);
                  }}
                  style={({ pressed }) => ({
                    width: theme.sizes.touchTarget,
                    height: theme.sizes.touchTarget,
                    alignItems: "center",
                    justifyContent: "center",
                    borderRadius: theme.radius.full,
                    backgroundColor: mineEmoji.has(emoji)
                      ? theme.colors.accentSoft
                      : pressed
                        ? theme.colors.hover
                        : "transparent",
                  })}
                >
                  <Text variant="section-heading">{emoji}</Text>
                </Pressable>
              ))}
            </View>
          ) : null}
          <View
            style={[
              card,
              {
                flexDirection: "row",
                gap: theme.spacing[3],
                padding: theme.spacing[3],
              },
            ]}
          >
            <ChatAvatar name={authorName} size={36} />
            <View style={{ flex: 1 }}>
              <View
                style={{
                  flexDirection: "row",
                  alignItems: "baseline",
                  gap: theme.spacing[2],
                }}
              >
                <Text
                  variant="subheading"
                  numberOfLines={1}
                  style={{ flexShrink: 1 }}
                >
                  {authorName}
                </Text>
                <Text variant="metadata" tone="muted">
                  {clockText(message.createdAt)}
                </Text>
              </View>
              <Text
                variant="prose"
                numberOfLines={4}
                style={{ lineHeight: 22 }}
              >
                {displayText(message)}
              </Text>
            </View>
          </View>
          {confirming ? (
            <View
              accessibilityRole="alert"
              style={[
                card,
                { padding: theme.spacing[4], gap: theme.spacing[3] },
              ]}
            >
              <Text variant="section-heading">{copy.actions.deleteTitle}</Text>
              <Text variant="body" tone="muted">
                {copy.actions.deleteHint}
              </Text>
              <View style={{ flexDirection: "row", gap: theme.spacing[3] }}>
                <Pressable
                  accessibilityRole="button"
                  accessibilityLabel={copy.common.cancel}
                  onPress={() => setConfirming(false)}
                  style={{
                    flex: 1,
                    minHeight: theme.sizes.touchTarget,
                    alignItems: "center",
                    justifyContent: "center",
                    borderRadius: theme.radius.lg,
                    backgroundColor: theme.colors.subtle,
                  }}
                >
                  <Text variant="label">{copy.common.cancel}</Text>
                </Pressable>
                <Pressable
                  accessibilityRole="button"
                  accessibilityLabel={copy.actions.deleteConfirm}
                  onPress={done(() => onDelete(message))}
                  style={{
                    flex: 1,
                    minHeight: theme.sizes.touchTarget,
                    alignItems: "center",
                    justifyContent: "center",
                    borderRadius: theme.radius.lg,
                    backgroundColor: theme.colors.danger,
                  }}
                >
                  <Text
                    variant="label"
                    style={{ color: theme.colors.onDanger }}
                  >
                    {copy.actions.deleteConfirm}
                  </Text>
                </Pressable>
              </View>
            </View>
          ) : entries.length > 0 || actions.remove ? (
            <View style={card}>
              {entries.map((entry, index) => (
                <MenuRow key={entry.key} entry={entry} first={index === 0} />
              ))}
              {actions.remove ? (
                <MenuRow
                  entry={{
                    key: "delete",
                    label: copy.actions.delete,
                    icon: "Trash2",
                    danger: true,
                    run: () => setConfirming(true),
                  }}
                  first={entries.length === 0}
                />
              ) : null}
            </View>
          ) : null}
        </View>
      </View>
    </Modal>
  );
}

function MenuRow({
  entry,
  first,
}: {
  readonly entry: Entry;
  readonly first: boolean;
}): React.ReactNode {
  const theme = useTheme();
  return (
    <Pressable
      accessibilityRole="button"
      accessibilityLabel={entry.label}
      onPress={entry.run}
      style={({ pressed }) => ({
        minHeight: 52,
        flexDirection: "row",
        alignItems: "center",
        justifyContent: "space-between",
        paddingHorizontal: theme.spacing[4],
        borderTopWidth: first ? 0 : theme.borderWidth.hairline,
        borderTopColor: theme.colors.line,
        backgroundColor: pressed ? theme.colors.hover : "transparent",
      })}
    >
      <Text variant="subheading" tone={entry.danger ? "danger" : "default"}>
        {entry.label}
      </Text>
      <Icon
        name={entry.icon}
        size={18}
        tone={entry.danger ? "danger" : "muted"}
      />
    </Pressable>
  );
}

import React, { useEffect, useMemo, useRef, useState } from "react";
import { Pressable, TextInput, View } from "react-native";
import { useSafeAreaInsets } from "react-native-safe-area-context";
import {
  chatTextLength,
  type ChatMentionInput,
  type ChatMentionables,
} from "@notrelix/features-chat/core";
import { Icon, Text, hapticSelection, useTheme } from "@notrelix/ui-mobile";
import { copy } from "../copy";
import {
  EMPTY_DRAFT,
  MESSAGE_LIMIT,
  mentionSuggestions,
  mentionTrigger,
  pickMention,
  prepareSend,
  type ChatPerson,
  type Draft,
} from "../model/composer-model";
import { MentionSuggestions } from "./mention-suggestions";

export interface ComposerSend {
  readonly content: string;
  readonly mentions: readonly ChatMentionInput[];
  readonly files: readonly File[];
}

export interface ComposerProps {
  readonly placeholder: string;
  readonly viewerId: string;
  readonly people: ReadonlyMap<string, ChatPerson>;
  readonly mentionables: ChatMentionables | undefined;
  readonly onSend: (send: ComposerSend) => void;
  /** Typing signals: `onTyping` on each change of a non-empty draft, `onStopTyping` when it empties, sends or blurs. */
  readonly onTyping?: () => void;
  readonly onStopTyping?: () => void;
  /** A message being edited: the draft starts with its text and sends as an edit. */
  readonly editing?: { readonly id: string; readonly text: string } | null;
  readonly onCancelEdit?: () => void;
  readonly pickFiles?: () => Promise<readonly File[]>;
  /** Shown under the field (the thread's "Gửi cả vào kênh"). */
  readonly footer?: React.ReactNode;
  readonly testID?: string;
}

/**
 * The composer: attach, the field with "@" suggestions, send. The draft grows
 * in place; suggestions rise above the field and the keyboard never covers it
 * (the screen lifts it).
 */
export function Composer({
  placeholder,
  viewerId,
  people,
  mentionables,
  onSend,
  onTyping,
  onStopTyping,
  editing,
  onCancelEdit,
  pickFiles,
  footer,
  testID,
}: ComposerProps): React.ReactNode {
  const theme = useTheme();
  const insets = useSafeAreaInsets();
  const [draft, setDraft] = useState<Draft>(EMPTY_DRAFT);
  const [caret, setCaret] = useState(0);
  const [files, setFiles] = useState<readonly File[]>([]);
  const input = useRef<React.ComponentRef<typeof TextInput>>(null);

  // Opening an edit loads its text; closing it clears the field.
  const editingId = editing?.id ?? null;
  useEffect(() => {
    if (editing) {
      setDraft({ text: editing.text, tracked: [] });
      setCaret(editing.text.length);
      input.current?.focus();
    }
    // The text is read once per edit.
  }, [editingId]);

  const trigger = useMemo(
    () => mentionTrigger(draft.text, caret),
    [draft.text, caret],
  );
  const suggestions = useMemo(
    () => mentionSuggestions(trigger, mentionables, people, viewerId),
    [trigger, mentionables, people, viewerId],
  );
  const check = prepareSend(draft);
  const length = chatTextLength(draft.text);
  // Files go with a message: text is required (as on the web).
  const canSend = check.ok;
  const tooLong = !check.ok && check.reason === "too-long";

  const change = (text: string) => {
    // A mention whose label no longer stands in the text is forgotten.
    setDraft({
      text,
      tracked: draft.tracked.filter((m) => text.includes(m.label)),
    });
    if (text.trim().length > 0) onTyping?.();
    else onStopTyping?.();
  };
  const send = () => {
    if (!check.ok) return;
    onStopTyping?.();
    onSend({ content: check.content, mentions: check.mentions, files });
    setDraft(EMPTY_DRAFT);
    setFiles([]);
    setCaret(0);
  };
  const pick = (person: ChatPerson) => {
    if (!trigger) return;
    hapticSelection();
    const next = pickMention(draft, trigger, caret, person);
    setDraft(next.draft);
    setCaret(next.caret);
  };
  const addAt = () => {
    const before = draft.text.slice(0, caret);
    const spacer = before.length === 0 || /\s$/u.test(before) ? "" : " ";
    const text = `${before}${spacer}@${draft.text.slice(caret)}`;
    setDraft({ ...draft, text });
    setCaret(before.length + spacer.length + 1);
    input.current?.focus();
  };

  return (
    <View
      style={{
        backgroundColor: theme.colors.panel,
        borderTopWidth: theme.borderWidth.hairline,
        borderTopColor: theme.colors.line,
      }}
    >
      <MentionSuggestions suggestions={suggestions} onPick={pick} />
      {editing ? (
        <View
          style={{
            flexDirection: "row",
            alignItems: "center",
            justifyContent: "space-between",
            paddingLeft: theme.spacing[4],
            backgroundColor: theme.colors.accentSoft,
          }}
        >
          <Text variant="label" style={{ color: theme.colors.onAccentSoft }}>
            {copy.composer.editing}
          </Text>
          <Pressable
            accessibilityRole="button"
            accessibilityLabel={copy.composer.cancelEdit}
            onPress={() => {
              setDraft(EMPTY_DRAFT);
              onCancelEdit?.();
            }}
            style={{
              minHeight: theme.sizes.touchTarget,
              justifyContent: "center",
              paddingHorizontal: theme.spacing[4],
            }}
          >
            <Text variant="label" tone="accent">
              {copy.common.cancel}
            </Text>
          </Pressable>
        </View>
      ) : null}
      {files.length > 0 ? (
        <View
          style={{
            flexDirection: "row",
            flexWrap: "wrap",
            gap: theme.spacing[2],
            paddingHorizontal: theme.spacing[4],
            paddingTop: theme.spacing[2],
          }}
        >
          {files.map((file, index) => (
            <Pressable
              key={`${file.name}-${index}`}
              accessibilityRole="button"
              accessibilityLabel={copy.composer.removeFile(file.name)}
              onPress={() => setFiles(files.filter((_, i) => i !== index))}
              style={{
                minHeight: 32,
                flexDirection: "row",
                alignItems: "center",
                gap: theme.spacing[1],
                paddingHorizontal: theme.spacing[3],
                borderRadius: theme.radius.full,
                backgroundColor: theme.colors.subtle,
              }}
            >
              <Text variant="label" numberOfLines={1} style={{ maxWidth: 180 }}>
                {file.name}
              </Text>
              <Icon name="X" size={14} tone="muted" />
            </Pressable>
          ))}
        </View>
      ) : null}
      <View
        style={{
          flexDirection: "row",
          alignItems: "flex-end",
          gap: theme.spacing[2],
          paddingHorizontal: theme.spacing[2],
          paddingVertical: theme.spacing[2],
        }}
      >
        {pickFiles && !editing ? (
          <Pressable
            accessibilityRole="button"
            accessibilityLabel={copy.composer.attach}
            onPress={() => {
              void pickFiles().then((picked) => {
                if (picked.length > 0) setFiles([...files, ...picked]);
              });
            }}
            style={({ pressed }) => ({
              width: theme.sizes.touchTarget,
              height: theme.sizes.touchTarget,
              alignItems: "center",
              justifyContent: "center",
              opacity: pressed ? 0.6 : 1,
            })}
          >
            <Icon name="Plus" size={24} tone="default" />
          </Pressable>
        ) : (
          <View style={{ width: theme.spacing[2] }} />
        )}
        <View
          style={{
            flex: 1,
            minHeight: theme.sizes.touchTarget,
            flexDirection: "row",
            alignItems: "flex-end",
            borderRadius: 22,
            backgroundColor: theme.colors.subtle,
            paddingLeft: theme.spacing[4],
          }}
        >
          <TextInput
            ref={input}
            testID={testID}
            accessibilityLabel={placeholder}
            placeholder={placeholder}
            placeholderTextColor={theme.colors.textMeta}
            value={draft.text}
            onChangeText={change}
            onSelectionChange={(event) =>
              setCaret(event.nativeEvent.selection.end)
            }
            onBlur={() => onStopTyping?.()}
            multiline
            style={{
              flex: 1,
              maxHeight: 120,
              paddingVertical: 12,
              color: theme.colors.text,
              fontFamily: theme.text.body.fontFamily,
              fontSize: 16,
              lineHeight: 22,
            }}
          />
          <Pressable
            accessibilityRole="button"
            accessibilityLabel={copy.composer.mention}
            onPress={addAt}
            style={{
              width: theme.sizes.touchTarget,
              height: theme.sizes.touchTarget,
              alignItems: "center",
              justifyContent: "center",
            }}
          >
            <Icon name="AtSign" size={22} tone="muted" />
          </Pressable>
        </View>
        {canSend ? (
          <Pressable
            accessibilityRole="button"
            accessibilityLabel={
              editing ? copy.composer.saveEdit : copy.composer.send
            }
            accessibilityState={{ disabled: tooLong }}
            disabled={tooLong}
            onPress={send}
            style={({ pressed }) => ({
              width: theme.sizes.touchTarget,
              height: theme.sizes.touchTarget,
              borderRadius: theme.sizes.touchTarget / 2,
              alignItems: "center",
              justifyContent: "center",
              backgroundColor: theme.colors.accent,
              opacity: tooLong ? 0.5 : pressed ? 0.85 : 1,
            })}
          >
            <Icon
              name={editing ? "Check" : "ArrowUp"}
              size={22}
              tone="onAccent"
            />
          </Pressable>
        ) : null}
      </View>
      {files.length > 0 && !canSend && !tooLong ? (
        <Text
          variant="metadata"
          tone="muted"
          style={{ paddingHorizontal: theme.spacing[4] }}
        >
          {copy.composer.needsText}
        </Text>
      ) : null}
      {length >= MESSAGE_LIMIT - 200 ? (
        <Text
          variant="metadata"
          tone={tooLong ? "danger" : "muted"}
          style={{ paddingHorizontal: theme.spacing[4] }}
        >
          {tooLong
            ? copy.composer.tooLong(MESSAGE_LIMIT)
            : `${length}/${MESSAGE_LIMIT}`}
        </Text>
      ) : null}
      {footer}
      <View style={{ height: insets.bottom }} />
    </View>
  );
}

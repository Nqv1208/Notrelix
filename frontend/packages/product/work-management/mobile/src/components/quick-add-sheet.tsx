import React, { useEffect, useState } from "react";
import {
  KeyboardAvoidingView,
  Modal,
  Platform,
  Pressable,
  StyleSheet,
  View,
} from "react-native";
import { useSafeAreaInsets } from "react-native-safe-area-context";
import {
  Button,
  Chip,
  IconButton,
  Text,
  TextField,
  useTheme,
} from "@notrelix/ui-mobile";
import type { BoardEntry } from "../data/feed-queries";
import type { NewItemInput } from "../data/use-create-item";
import { copy } from "../copy";
import { presetDay, type DuePresetId } from "../model/calendar";

const DAY_CHIPS: readonly { id: DuePresetId; label: string }[] = [
  { id: "today", label: copy.pickers.today },
  { id: "tomorrow", label: copy.pickers.tomorrow },
  { id: "end-of-week", label: copy.pickers.endOfWeek },
  { id: "next-week", label: copy.pickers.nextWeek },
];

/** `YYYY-MM-DD` of a local day. */
export function dayKey(date: Date): string {
  const two = (n: number) => String(n).padStart(2, "0");
  return `${date.getFullYear()}-${two(date.getMonth() + 1)}-${two(date.getDate())}`;
}

/** The Boards a new item can be added to. */
export function addableBoards(
  boards: readonly BoardEntry[] | undefined,
): BoardEntry[] {
  return (boards ?? []).filter((b) => b.canAddItems && !b.archived);
}

export interface QuickAddSheetProps {
  readonly visible: boolean;
  readonly onClose: () => void;
  readonly boards: readonly BoardEntry[];
  readonly defaultBoardId: string | null;
  readonly now: number;
  readonly submitting: boolean;
  /** Resolves true when the item was created (the sheet then closes). */
  readonly onCreate: (input: NewItemInput) => Promise<boolean>;
}

/** "Công việc mới": title first; board and due grow in place when asked for. */
export function QuickAddSheet({
  visible,
  onClose,
  boards,
  defaultBoardId,
  now,
  submitting,
  onCreate,
}: QuickAddSheetProps): React.ReactNode {
  const theme = useTheme();
  const insets = useSafeAreaInsets();
  const [title, setTitle] = useState("");
  const [description, setDescription] = useState("");
  const [boardId, setBoardId] = useState<string | null>(defaultBoardId);
  const [dueId, setDueId] = useState<DuePresetId | null>(null);
  const [panel, setPanel] = useState<"board" | "due" | null>(null);

  useEffect(() => {
    if (!visible) return;
    setTitle("");
    setDescription("");
    setDueId(null);
    setPanel(null);
    setBoardId(defaultBoardId ?? boards[0]?.id ?? null);
    // Reset only when the sheet opens.
  }, [visible]);

  const board = boards.find((b) => b.id === boardId) ?? null;
  const canCreate = title.trim().length > 0 && board !== null && !submitting;
  const submit = async () => {
    if (!canCreate || !board) return;
    const ok = await onCreate({
      boardId: board.id,
      name: title.trim(),
      ...(description.trim() ? { descriptionMd: description.trim() } : {}),
      ...(dueId ? { dueDay: dayKey(presetDay(dueId, now)) } : {}),
    });
    if (ok) onClose();
  };

  return (
    <Modal
      visible={visible}
      transparent
      animationType="slide"
      onRequestClose={onClose}
      statusBarTranslucent
    >
      <KeyboardAvoidingView
        behavior={Platform.OS === "ios" ? "padding" : undefined}
        style={{ flex: 1, justifyContent: "flex-end" }}
      >
        <Pressable
          accessibilityRole="button"
          accessibilityLabel={copy.quickAdd.close}
          onPress={onClose}
          style={[
            StyleSheet.absoluteFill,
            { backgroundColor: theme.colors.scrim },
          ]}
        />
        <View
          accessibilityViewIsModal
          style={{
            backgroundColor: theme.colors.raised,
            borderTopLeftRadius: theme.radius.xl + 6,
            borderTopRightRadius: theme.radius.xl + 6,
            paddingHorizontal: theme.spacing[4],
            paddingTop: theme.spacing[4],
            paddingBottom: insets.bottom + theme.spacing[3],
            gap: theme.spacing[3],
          }}
        >
          <View
            style={{
              flexDirection: "row",
              alignItems: "center",
              justifyContent: "space-between",
            }}
          >
            <Text variant="sheet-title" accessibilityRole="header">
              {copy.quickAdd.title}
            </Text>
            <IconButton
              icon="X"
              accessibilityLabel={copy.quickAdd.close}
              onPress={onClose}
            />
          </View>
          <TextField
            label={copy.quickAdd.titleLabel}
            value={title}
            onChangeText={setTitle}
            autoFocus
            returnKeyType="done"
            onSubmitEditing={() => void submit()}
          />
          <TextField
            label={copy.quickAdd.description}
            placeholder={copy.quickAdd.description}
            value={description}
            onChangeText={setDescription}
            multiline
          />
          <View style={{ flexDirection: "row", gap: theme.spacing[2] }}>
            <Chip
              label={board?.title ?? copy.quickAdd.pickBoard}
              icon="LayoutGrid"
              selected={panel === "board"}
              onPress={() => setPanel(panel === "board" ? null : "board")}
            />
            <Chip label={copy.quickAdd.status} />
            <Chip
              label={
                DAY_CHIPS.find((c) => c.id === dueId)?.label ??
                copy.quickAdd.due
              }
              icon="Calendar"
              selected={panel === "due" || dueId !== null}
              onPress={() => setPanel(panel === "due" ? null : "due")}
            />
          </View>
          {panel === "board" ? (
            boards.length === 0 ? (
              <Text variant="body" tone="muted">
                {copy.quickAdd.noBoards}
              </Text>
            ) : (
              <View
                style={{
                  flexDirection: "row",
                  flexWrap: "wrap",
                  gap: theme.spacing[2],
                }}
              >
                {boards.map((b) => (
                  <Chip
                    key={b.id}
                    label={b.title}
                    selected={b.id === boardId}
                    onPress={() => {
                      setBoardId(b.id);
                      setPanel(null);
                    }}
                  />
                ))}
              </View>
            )
          ) : null}
          {panel === "due" ? (
            <View
              style={{
                flexDirection: "row",
                flexWrap: "wrap",
                gap: theme.spacing[2],
              }}
            >
              {DAY_CHIPS.map((chip) => (
                <Chip
                  key={chip.id}
                  label={chip.label}
                  selected={chip.id === dueId}
                  onPress={() => {
                    setDueId(chip.id === dueId ? null : chip.id);
                    setPanel(null);
                  }}
                />
              ))}
            </View>
          ) : null}
          <Button
            title={copy.quickAdd.create}
            onPress={() => void submit()}
            disabled={!canCreate}
            loading={submitting}
            fullWidth
          />
        </View>
      </KeyboardAvoidingView>
    </Modal>
  );
}

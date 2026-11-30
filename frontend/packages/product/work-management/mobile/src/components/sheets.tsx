import React, { useEffect, useMemo, useState } from "react";
import { Pressable, View } from "react-native";
import {
  Avatar,
  Chip,
  Icon,
  IconButton,
  Sheet,
  Text,
  TextField,
  hapticSelection,
  useTheme,
} from "@notrelix/ui-mobile";
import { copy } from "../copy";
import {
  TIME_CHOICES,
  dueFromDay,
  monthGrid,
  presetDay,
  sameDay,
  timeOf,
  type DuePresetId,
} from "../model/calendar";
import type { PersonChoice, StatusChoice } from "../model/item-model";
import { mentionSuggestions } from "../model/mentions";
import { StatusGlyph } from "./glyphs";

function SheetHeader({
  title,
  onDone,
}: {
  readonly title: string;
  readonly onDone?: () => void;
}): React.ReactNode {
  const theme = useTheme();
  return (
    <View
      style={{
        flexDirection: "row",
        alignItems: "center",
        justifyContent: "space-between",
        paddingHorizontal: theme.spacing[4],
        minHeight: theme.sizes.touchTarget,
      }}
    >
      <Text variant="sheet-title" accessibilityRole="header">
        {title}
      </Text>
      {onDone ? (
        <Pressable
          accessibilityRole="button"
          accessibilityLabel={copy.pickers.done}
          hitSlop={12}
          onPress={onDone}
        >
          <Text variant="label" tone="accent">
            {copy.pickers.done}
          </Text>
        </Pressable>
      ) : null}
    </View>
  );
}

// ─── Status ──────────────────────────────────────────────────────────────

export interface StatusSheetProps {
  readonly visible: boolean;
  readonly onClose: () => void;
  readonly choices: readonly StatusChoice[];
  readonly selectedId: string | null;
  readonly onPick: (choice: StatusChoice) => void;
}

export function StatusSheet({
  visible,
  onClose,
  choices,
  selectedId,
  onPick,
}: StatusSheetProps): React.ReactNode {
  const theme = useTheme();
  return (
    <Sheet visible={visible} onClose={onClose}>
      <SheetHeader title={copy.pickers.statusTitle} />
      {choices.map((choice) => {
        const selected = choice.optionId === selectedId;
        return (
          <Pressable
            key={choice.optionId}
            accessibilityRole="button"
            accessibilityLabel={choice.label}
            accessibilityState={{ selected }}
            onPress={() => {
              hapticSelection();
              onClose();
              if (!selected) onPick(choice);
            }}
            style={({ pressed }) => ({
              minHeight: theme.sizes.touchTarget + 4,
              flexDirection: "row",
              alignItems: "center",
              gap: theme.spacing[3],
              paddingHorizontal: theme.spacing[4],
              backgroundColor: pressed ? theme.colors.hover : "transparent",
            })}
          >
            <StatusGlyph bucket={choice.bucket} />
            <Text variant="subheading" style={{ flex: 1 }}>
              {choice.label}
            </Text>
            {selected ? <Icon name="Check" size={20} tone="accent" /> : null}
          </Pressable>
        );
      })}
    </Sheet>
  );
}

// ─── Assignee ────────────────────────────────────────────────────────────

export interface AssigneeSheetProps {
  readonly visible: boolean;
  readonly onClose: () => void;
  readonly people: readonly PersonChoice[];
  readonly selectedIds: readonly string[];
  readonly onSubmit: (people: readonly PersonChoice[]) => void;
}

export function AssigneeSheet({
  visible,
  onClose,
  people,
  selectedIds,
  onSubmit,
}: AssigneeSheetProps): React.ReactNode {
  const theme = useTheme();
  const [picked, setPicked] = useState<readonly string[]>(selectedIds);
  const [query, setQuery] = useState("");
  useEffect(() => {
    if (visible) {
      setPicked(selectedIds);
      setQuery("");
    }
  }, [visible, selectedIds]);
  const shown = useMemo(
    () => (query ? mentionSuggestions(people, query, 50) : people),
    [people, query],
  );
  const toggle = (id: string) => {
    hapticSelection();
    setPicked((list) =>
      list.includes(id) ? list.filter((x) => x !== id) : [...list, id],
    );
  };
  return (
    <Sheet visible={visible} onClose={onClose}>
      <SheetHeader
        title={copy.pickers.assigneeTitle}
        onDone={() => {
          onClose();
          onSubmit(people.filter((p) => picked.includes(p.userId)));
        }}
      />
      <View style={{ paddingHorizontal: theme.spacing[4] }}>
        <TextField
          label={copy.pickers.searchPeople}
          placeholder={copy.pickers.searchPeople}
          value={query}
          onChangeText={setQuery}
        />
      </View>
      <Text
        variant="label"
        tone="muted"
        style={{ padding: theme.spacing[4], paddingBottom: theme.spacing[1] }}
      >
        {copy.pickers.boardMembers}
      </Text>
      {shown.length === 0 ? (
        <Text variant="body" tone="muted" style={{ padding: theme.spacing[4] }}>
          {copy.pickers.noPeople}
        </Text>
      ) : null}
      {shown.map((person) => {
        const selected = picked.includes(person.userId);
        return (
          <Pressable
            key={person.userId}
            accessibilityRole="button"
            accessibilityLabel={person.name}
            accessibilityState={{ selected }}
            onPress={() => toggle(person.userId)}
            style={({ pressed }) => ({
              minHeight: 56,
              flexDirection: "row",
              alignItems: "center",
              gap: theme.spacing[3],
              paddingHorizontal: theme.spacing[4],
              backgroundColor: pressed ? theme.colors.hover : "transparent",
            })}
          >
            <Avatar name={person.name} size={40} />
            <Text variant="subheading" style={{ flex: 1 }}>
              {person.name}
            </Text>
            {selected ? <Icon name="Check" size={20} tone="accent" /> : null}
          </Pressable>
        );
      })}
      <Pressable
        accessibilityRole="button"
        accessibilityLabel={copy.pickers.unassign}
        onPress={() => setPicked([])}
        style={{
          minHeight: 56,
          flexDirection: "row",
          alignItems: "center",
          gap: theme.spacing[3],
          paddingHorizontal: theme.spacing[4],
        }}
      >
        <Icon name="User" size={20} />
        <Text variant="subheading" tone="muted">
          {copy.pickers.unassign}
        </Text>
      </Pressable>
    </Sheet>
  );
}

// ─── Due ─────────────────────────────────────────────────────────────────

export interface DueSheetProps {
  readonly visible: boolean;
  readonly onClose: () => void;
  readonly value: string | null;
  readonly now: number;
  /** `null` clears the due date. */
  readonly onSubmit: (dueAt: string | null) => void;
}

const PRESETS: readonly { id: DuePresetId; label: string }[] = [
  { id: "today", label: copy.pickers.today },
  { id: "tomorrow", label: copy.pickers.tomorrow },
  { id: "end-of-week", label: copy.pickers.endOfWeek },
  { id: "next-week", label: copy.pickers.nextWeek },
];

export function DueSheet({
  visible,
  onClose,
  value,
  now,
  onSubmit,
}: DueSheetProps): React.ReactNode {
  const theme = useTheme();
  const start = value ? new Date(value) : new Date(now);
  const [day, setDay] = useState<Date>(start);
  const [time, setTime] = useState<string | null>(timeOf(value));
  const [month, setMonth] = useState({
    year: start.getFullYear(),
    month: start.getMonth(),
  });
  useEffect(() => {
    if (!visible) return;
    const from = value ? new Date(value) : new Date(now);
    setDay(from);
    setTime(timeOf(value));
    setMonth({ year: from.getFullYear(), month: from.getMonth() });
    // Reset only when the sheet opens.
  }, [visible]);
  const today = new Date(now);
  const grid = useMemo(() => monthGrid(month.year, month.month), [month]);
  const shift = (by: number) => {
    const next = new Date(month.year, month.month + by, 1);
    setMonth({ year: next.getFullYear(), month: next.getMonth() });
  };
  const choose = (date: Date) => {
    hapticSelection();
    setDay(date);
    setMonth({ year: date.getFullYear(), month: date.getMonth() });
  };
  return (
    <Sheet visible={visible} onClose={onClose}>
      <SheetHeader
        title={copy.pickers.dueTitle}
        onDone={() => {
          onClose();
          onSubmit(dueFromDay(day, time));
        }}
      />
      <View
        style={{
          flexDirection: "row",
          gap: theme.spacing[2],
          paddingHorizontal: theme.spacing[4],
          paddingBottom: theme.spacing[2],
        }}
      >
        {PRESETS.map((preset) => (
          <Chip
            key={preset.id}
            label={preset.label}
            onPress={() => choose(presetDay(preset.id, now))}
          />
        ))}
      </View>
      <View
        style={{
          flexDirection: "row",
          alignItems: "center",
          justifyContent: "space-between",
          paddingHorizontal: theme.spacing[4],
        }}
      >
        <Text variant="subheading">
          {copy.pickers.month(month.month + 1, month.year)}
        </Text>
        <View style={{ flexDirection: "row" }}>
          <IconButton
            icon="ChevronLeft"
            accessibilityLabel={copy.pickers.previousMonth}
            onPress={() => shift(-1)}
          />
          <IconButton
            icon="ChevronRight"
            accessibilityLabel={copy.pickers.nextMonth}
            onPress={() => shift(1)}
          />
        </View>
      </View>
      <View
        style={{ flexDirection: "row", paddingHorizontal: theme.spacing[2] }}
      >
        {copy.pickers.weekdayHeads.map((head) => (
          <Text
            key={head}
            variant="metadata"
            tone="meta"
            style={{ flex: 1, textAlign: "center" }}
          >
            {head}
          </Text>
        ))}
      </View>
      {grid.map((week, index) => (
        <View
          key={index}
          style={{ flexDirection: "row", paddingHorizontal: theme.spacing[2] }}
        >
          {week.map((cell) => {
            const selected = sameDay(cell.date, day);
            const isToday = sameDay(cell.date, today);
            return (
              <Pressable
                key={cell.date.toISOString()}
                accessibilityRole="button"
                accessibilityLabel={cell.date.toLocaleDateString("vi-VN")}
                accessibilityState={{ selected }}
                onPress={() => choose(cell.date)}
                style={{
                  flex: 1,
                  height: theme.sizes.touchTarget,
                  alignItems: "center",
                  justifyContent: "center",
                }}
              >
                <View
                  style={{
                    width: 38,
                    height: 38,
                    borderRadius: 19,
                    alignItems: "center",
                    justifyContent: "center",
                    backgroundColor: selected
                      ? theme.colors.accent
                      : "transparent",
                    borderWidth: isToday && !selected ? 1.5 : 0,
                    borderColor: theme.colors.accent,
                  }}
                >
                  <Text
                    variant="body"
                    tone={
                      selected ? "onAccent" : cell.inMonth ? "default" : "meta"
                    }
                  >
                    {cell.day}
                  </Text>
                </View>
              </Pressable>
            );
          })}
        </View>
      ))}
      <Pressable
        accessibilityRole="switch"
        accessibilityLabel={copy.pickers.withTime}
        accessibilityState={{ checked: time !== null }}
        onPress={() => setTime(time ? null : "09:00")}
        style={{
          minHeight: theme.sizes.touchTarget + 4,
          flexDirection: "row",
          alignItems: "center",
          gap: theme.spacing[3],
          paddingHorizontal: theme.spacing[4],
        }}
      >
        <Icon name="Clock" size={20} />
        <Text variant="subheading" style={{ flex: 1 }}>
          {copy.pickers.withTime}
        </Text>
        <Text variant="label" tone={time ? "accent" : "meta"}>
          {time ?? "—"}
        </Text>
      </Pressable>
      {time ? (
        <View
          style={{
            flexDirection: "row",
            gap: theme.spacing[2],
            paddingHorizontal: theme.spacing[4],
          }}
        >
          {TIME_CHOICES.map((choice) => (
            <Chip
              key={choice}
              label={choice}
              selected={choice === time}
              onPress={() => setTime(choice)}
            />
          ))}
        </View>
      ) : null}
      <Pressable
        accessibilityRole="button"
        accessibilityLabel={copy.pickers.clearDue}
        onPress={() => {
          onClose();
          onSubmit(null);
        }}
        style={{
          minHeight: theme.sizes.touchTarget + 4,
          flexDirection: "row",
          alignItems: "center",
          gap: theme.spacing[3],
          paddingHorizontal: theme.spacing[4],
        }}
      >
        <Icon name="Trash2" size={20} tone="danger" />
        <Text variant="subheading" tone="danger">
          {copy.pickers.clearDue}
        </Text>
      </Pressable>
    </Sheet>
  );
}

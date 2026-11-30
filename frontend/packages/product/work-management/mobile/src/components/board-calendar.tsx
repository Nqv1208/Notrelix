import React, { useMemo } from "react";
import { Pressable, View } from "react-native";
import {
  IconButton,
  Text,
  hapticSelection,
  useTheme,
} from "@notrelix/ui-mobile";
import { copy } from "../copy";
import {
  dayHeading,
  dayKeyOf,
  dayMarks,
  groupByDueDay,
  type BoardCardView,
  type BoardLaneView,
} from "../model/board-model";
import { monthGrid, sameDay } from "../model/calendar";

export interface BoardCalendarProps {
  readonly year: number;
  /** 0-based. */
  readonly month: number;
  readonly onMonthChange: (year: number, month: number) => void;
  readonly lanes: readonly BoardLaneView[];
  readonly selected: Date;
  readonly onSelect: (day: Date) => void;
  readonly now: number;
  /** One row of the selected day (the same row the list draws). */
  readonly renderCard: (card: BoardCardView) => React.ReactNode;
}

/** Board-Calendar: the month with a dot under each day that has items due, and the selected day's items below. */
export function BoardCalendar({
  year,
  month,
  onMonthChange,
  lanes,
  selected,
  onSelect,
  now,
  renderCard,
}: BoardCalendarProps): React.ReactNode {
  const theme = useTheme();
  const grid = useMemo(() => monthGrid(year, month), [year, month]);
  const byDay = useMemo(() => groupByDueDay(lanes), [lanes]);
  const today = new Date(now);
  const shift = (by: number) => {
    const next = new Date(year, month + by, 1);
    onMonthChange(next.getFullYear(), next.getMonth());
  };
  const day = byDay.get(dayKeyOf(selected)) ?? [];
  return (
    <View>
      <View
        style={{
          flexDirection: "row",
          alignItems: "center",
          justifyContent: "space-between",
          paddingLeft: theme.spacing[4],
          paddingRight: theme.spacing[1],
        }}
      >
        <Text variant="calendar-title" accessibilityRole="header">
          {copy.pickers.month(month + 1, year)}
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
        style={{ flexDirection: "row", paddingHorizontal: theme.spacing[4] }}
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
          style={{ flexDirection: "row", paddingHorizontal: theme.spacing[4] }}
        >
          {week.map((cell) => {
            const marks = dayMarks(byDay.get(dayKeyOf(cell.date)));
            const isSelected = sameDay(cell.date, selected);
            const isToday = sameDay(cell.date, today);
            return (
              <Pressable
                key={cell.date.toISOString()}
                accessibilityRole="button"
                accessibilityLabel={`${cell.date.toLocaleDateString("vi-VN")}${marks.count ? `, ${copy.board.count(marks.count)}` : ""}`}
                accessibilityState={{ selected: isSelected }}
                onPress={() => {
                  hapticSelection();
                  onSelect(cell.date);
                }}
                style={{
                  flex: 1,
                  height: 48,
                  alignItems: "center",
                  justifyContent: "center",
                  gap: 2,
                }}
              >
                <View
                  style={{
                    width: 34,
                    height: 34,
                    borderRadius: 17,
                    alignItems: "center",
                    justifyContent: "center",
                    backgroundColor: isSelected
                      ? theme.colors.accent
                      : "transparent",
                    borderWidth: isToday && !isSelected ? 1.5 : 0,
                    borderColor: theme.colors.accent,
                  }}
                >
                  <Text
                    variant="body"
                    tone={
                      isSelected
                        ? "onAccent"
                        : cell.inMonth
                          ? "default"
                          : "meta"
                    }
                  >
                    {cell.day}
                  </Text>
                </View>
                <View
                  style={{
                    width: 5,
                    height: 5,
                    borderRadius: 2.5,
                    backgroundColor:
                      marks.count === 0
                        ? "transparent"
                        : marks.overdue
                          ? theme.colors.danger
                          : theme.colors.accent,
                  }}
                />
              </Pressable>
            );
          })}
        </View>
      ))}
      <View
        accessibilityRole="header"
        style={{
          flexDirection: "row",
          gap: theme.spacing[2],
          paddingHorizontal: theme.spacing[4],
          paddingTop: theme.spacing[4],
          paddingBottom: theme.spacing[2],
          borderTopWidth: theme.borderWidth.hairline,
          borderTopColor: theme.colors.line,
          marginTop: theme.spacing[2],
        }}
      >
        <Text variant="label" tone="muted">
          {dayHeading(selected)}
        </Text>
        <Text variant="label" tone="meta">
          {copy.board.count(day.length)}
        </Text>
      </View>
      {day.length === 0 ? (
        <Text variant="body" tone="muted" style={{ padding: theme.spacing[4] }}>
          {copy.board.dayEmpty}
        </Text>
      ) : (
        day.map((card) => (
          <React.Fragment key={card.id}>{renderCard(card)}</React.Fragment>
        ))
      )}
    </View>
  );
}

import React, { useEffect, useMemo, useState } from "react";
import { Pressable, ScrollView, View } from "react-native";
import {
  Button,
  Chip,
  Sheet,
  Text,
  hapticSelection,
  useTheme,
} from "@notrelix/ui-mobile";
import { copy } from "../copy";
import { clock, shortDate } from "../model/inbox-model";
import {
  CUSTOM_SNOOZE_TIMES,
  snoozeAt,
  snoozeDays,
  snoozeOptions,
} from "../model/snooze";

export interface SnoozeSheetProps {
  readonly visible: boolean;
  readonly onClose: () => void;
  readonly now: number;
  /** When the notification should come back (ISO). */
  readonly onSubmit: (until: string) => void;
}

/** "Nhắc lại sau": quick choices, then "Chọn ngày và giờ…" grows in place. */
export function SnoozeSheet({
  visible,
  onClose,
  now,
  onSubmit,
}: SnoozeSheetProps): React.ReactNode {
  const theme = useTheme();
  const options = useMemo(() => snoozeOptions(now), [now]);
  const days = useMemo(() => snoozeDays(now), [now]);
  const [custom, setCustom] = useState(false);
  const [day, setDay] = useState<Date>(days[0]!);
  const [time, setTime] = useState<string>("08:00");
  useEffect(() => {
    if (visible) {
      setCustom(false);
      setDay(days[0]!);
      setTime("08:00");
    }
    // Reset only when the sheet opens.
  }, [visible]);
  const chosen = snoozeAt(day, time);
  const past = chosen.getTime() <= now;
  const submit = (until: string) => {
    hapticSelection();
    onClose();
    onSubmit(until);
  };
  const row = (
    key: string,
    label: string,
    detail: string | null,
    onPress: () => void,
    accent = false,
  ) => (
    <Pressable
      key={key}
      accessibilityRole="button"
      accessibilityLabel={detail ? `${label}, ${detail}` : label}
      onPress={onPress}
      style={({ pressed }) => ({
        minHeight: 56,
        flexDirection: "row",
        alignItems: "center",
        justifyContent: "space-between",
        paddingHorizontal: theme.spacing[5],
        backgroundColor: pressed ? theme.colors.hover : "transparent",
      })}
    >
      <Text variant="subheading" tone={accent ? "accent" : "default"}>
        {label}
      </Text>
      {detail ? (
        <Text variant="body" tone="muted">
          {detail}
        </Text>
      ) : null}
    </Pressable>
  );
  return (
    <Sheet visible={visible} onClose={onClose} title={copy.snoozeSheet.title}>
      <Text
        variant="metadata"
        tone="muted"
        style={{
          paddingHorizontal: theme.spacing[5],
          paddingBottom: theme.spacing[2],
        }}
      >
        {copy.snoozeSheet.hint}
      </Text>
      {options.map((option) =>
        row(option.id, option.label, option.detail, () => submit(option.until)),
      )}
      {custom ? (
        <View
          style={{
            gap: theme.spacing[3],
            paddingHorizontal: theme.spacing[4],
            paddingTop: theme.spacing[2],
            paddingBottom: theme.spacing[2],
          }}
        >
          <Text variant="label" tone="muted">
            {copy.snoozeSheet.dayLabel}
          </Text>
          <ScrollView
            horizontal
            showsHorizontalScrollIndicator={false}
            contentContainerStyle={{ gap: theme.spacing[2] }}
          >
            {days.map((d, i) => (
              <Chip
                key={d.toISOString()}
                label={
                  i === 0
                    ? copy.snoozeSheet.today
                    : i === 1
                      ? copy.snoozeSheet.tomorrowDay
                      : `${copy.weekdays[d.getDay()]!} ${shortDate(d)}`
                }
                selected={d.toDateString() === day.toDateString()}
                onPress={() => setDay(d)}
              />
            ))}
          </ScrollView>
          <Text variant="label" tone="muted">
            {copy.snoozeSheet.timeLabel}
          </Text>
          <ScrollView
            horizontal
            showsHorizontalScrollIndicator={false}
            contentContainerStyle={{ gap: theme.spacing[2] }}
          >
            {CUSTOM_SNOOZE_TIMES.map((t) => (
              <Chip
                key={t}
                label={t}
                selected={t === time}
                disabled={snoozeAt(day, t).getTime() <= now}
                onPress={() => setTime(t)}
              />
            ))}
          </ScrollView>
          <Button
            title={`${copy.snoozeSheet.done} · ${clock(chosen)} ${shortDate(chosen)}`}
            size="lg"
            disabled={past}
            onPress={() => submit(chosen.toISOString())}
          />
        </View>
      ) : (
        row(
          "custom",
          copy.snoozeSheet.custom,
          null,
          () => setCustom(true),
          true,
        )
      )}
    </Sheet>
  );
}

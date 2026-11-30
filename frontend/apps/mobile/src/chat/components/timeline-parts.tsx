import React from "react";
import { Pressable, View } from "react-native";
import { Icon, Text, useTheme } from "@notrelix/ui-mobile";
import { copy } from "../copy";
import { clockText, dayLabel } from "../model/time";

/** "Hôm nay" and the other day separators: a centred pill. */
export function DaySeparator({
  dayKey,
  now,
}: {
  readonly dayKey: string;
  readonly now: number;
}): React.ReactNode {
  const theme = useTheme();
  return (
    <View style={{ alignItems: "center", paddingVertical: theme.spacing[3] }}>
      <View
        accessible
        accessibilityRole="header"
        accessibilityLabel={dayLabel(dayKey, now)}
        style={{
          paddingHorizontal: theme.spacing[3],
          paddingVertical: theme.spacing[1],
          borderRadius: theme.radius.full,
          backgroundColor: theme.colors.subtle,
        }}
      >
        <Text variant="label" tone="muted" accessibilityRole="none">
          {dayLabel(dayKey, now)}
        </Text>
      </View>
    </View>
  );
}

/** A pause of more than fifteen minutes inside a day: the time, centred. */
export function TimeSeparator({
  at,
}: {
  readonly at: string;
}): React.ReactNode {
  const theme = useTheme();
  return (
    <View style={{ alignItems: "center", paddingVertical: theme.spacing[2] }}>
      <Text variant="metadata" tone="muted">
        {clockText(at)}
      </Text>
    </View>
  );
}

/** The line before the first message the viewer has not read. */
export function UnreadDivider(): React.ReactNode {
  const theme = useTheme();
  return (
    <View
      accessible
      accessibilityLabel={copy.channel.unreadDivider}
      style={{
        flexDirection: "row",
        alignItems: "center",
        gap: theme.spacing[3],
        paddingHorizontal: theme.spacing[4],
        paddingVertical: theme.spacing[3],
      }}
    >
      <View
        style={{ flex: 1, height: 1, backgroundColor: theme.colors.accent }}
      />
      <Text variant="label" tone="accent">
        {copy.channel.unreadDivider}
      </Text>
      <View
        style={{ flex: 1, height: 1, backgroundColor: theme.colors.accent }}
      />
    </View>
  );
}

/** Who is typing, under the last message. */
export function TypingLine({
  names,
}: {
  readonly names: readonly string[];
}): React.ReactNode {
  const theme = useTheme();
  if (names.length === 0) return null;
  return (
    <View
      accessibilityLiveRegion="polite"
      accessibilityLabel={copy.channel.typing(names)}
      style={{
        flexDirection: "row",
        alignItems: "center",
        gap: theme.spacing[2],
        paddingHorizontal: theme.spacing[4],
        paddingVertical: theme.spacing[2],
      }}
    >
      <View style={{ flexDirection: "row", gap: 3 }}>
        {[0, 1, 2].map((dot) => (
          <View
            key={dot}
            style={{
              width: 6,
              height: 6,
              borderRadius: 3,
              backgroundColor:
                dot === 2 ? theme.colors.textMuted : theme.colors.lineStrong,
            }}
          />
        ))}
      </View>
      <Text
        variant="metadata"
        tone="muted"
        numberOfLines={1}
        style={{ flexShrink: 1 }}
      >
        {copy.channel.typing(names)}
      </Text>
    </View>
  );
}

/** "3 tin mới" or "Tin mới nhất": takes the reader back to the end. */
export function JumpToLatest({
  unseen,
  onPress,
}: {
  readonly unseen: number;
  readonly onPress: () => void;
}): React.ReactNode {
  const theme = useTheme();
  const label =
    unseen > 0 ? copy.channel.newMessages(unseen) : copy.channel.jumpToLatest;
  return (
    <Pressable
      accessibilityRole="button"
      accessibilityLabel={label}
      onPress={onPress}
      style={({ pressed }) => ({
        position: "absolute",
        right: theme.spacing[4],
        bottom: theme.spacing[3],
        minHeight: 40,
        flexDirection: "row",
        alignItems: "center",
        gap: theme.spacing[1],
        paddingHorizontal: theme.spacing[4],
        borderRadius: theme.radius.full,
        backgroundColor: unseen > 0 ? theme.colors.accent : theme.colors.raised,
        borderWidth: theme.borderWidth.control,
        borderColor: unseen > 0 ? theme.colors.accent : theme.colors.line,
        opacity: pressed ? 0.85 : 1,
      })}
    >
      <Icon
        name="ArrowDown"
        size={16}
        tone={unseen > 0 ? "onAccent" : "default"}
      />
      <Text variant="label" tone={unseen > 0 ? "onAccent" : "default"}>
        {label}
      </Text>
    </Pressable>
  );
}

/** The bar of a pushed chat screen: back to where it came from, a centred title and subtitle. */
export function NavBar({
  backLabel,
  onBack,
  title,
  subtitle,
  topInset,
}: {
  readonly backLabel: string;
  readonly onBack: () => void;
  readonly title: string;
  readonly subtitle?: string | null;
  readonly topInset: number;
}): React.ReactNode {
  const theme = useTheme();
  return (
    <View
      style={{
        paddingTop: topInset,
        backgroundColor: theme.colors.panel,
        borderBottomWidth: theme.borderWidth.hairline,
        borderBottomColor: theme.colors.line,
      }}
    >
      <View
        style={{ minHeight: 48, flexDirection: "row", alignItems: "center" }}
      >
        <View style={{ flex: 1, alignItems: "flex-start" }}>
          <Pressable
            accessibilityRole="button"
            accessibilityLabel={`${copy.common.back}, ${backLabel}`}
            onPress={onBack}
            hitSlop={8}
            style={{
              minHeight: theme.sizes.touchTarget,
              flexDirection: "row",
              alignItems: "center",
            }}
          >
            <Icon name="ChevronLeft" size={24} tone="accent" />
            <Text variant="body" tone="accent" numberOfLines={1}>
              {backLabel}
            </Text>
          </Pressable>
        </View>
        <View
          style={{ flex: 2, alignItems: "center" }}
          accessible
          accessibilityRole="header"
          accessibilityLabel={subtitle ? `${title}, ${subtitle}` : title}
        >
          <Text
            variant="subheading"
            numberOfLines={1}
            accessibilityRole="none"
            style={{ fontSize: 17 }}
          >
            {title}
          </Text>
          {subtitle ? (
            <Text
              variant="metadata"
              tone="muted"
              numberOfLines={1}
              accessibilityRole="none"
            >
              {subtitle}
            </Text>
          ) : null}
        </View>
        <View style={{ flex: 1 }} />
      </View>
    </View>
  );
}

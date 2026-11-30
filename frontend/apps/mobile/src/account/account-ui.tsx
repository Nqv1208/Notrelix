import React, { type ReactNode } from "react";
import { Pressable, ScrollView, View } from "react-native";
import { useSafeAreaInsets } from "react-native-safe-area-context";
import { Icon, Text, useTheme } from "@notrelix/ui-mobile";

/** A settings page: back link, large title, scrolling grouped content on the grouped canvas. */
export function AccountPage({
  title,
  backLabel,
  onBack,
  children,
  footer,
}: {
  readonly title: string;
  readonly backLabel: string;
  readonly onBack: () => void;
  readonly children: ReactNode;
  readonly footer?: ReactNode;
}): React.ReactNode {
  const theme = useTheme();
  const insets = useSafeAreaInsets();
  return (
    <View style={{ flex: 1, backgroundColor: theme.colors.canvas }}>
      <View style={{ paddingTop: insets.top }}>
        <Pressable
          accessibilityRole="button"
          accessibilityLabel={`Quay lại ${backLabel}`}
          onPress={onBack}
          style={{
            minHeight: theme.sizes.touchTarget,
            flexDirection: "row",
            alignItems: "center",
            alignSelf: "flex-start",
            paddingRight: theme.spacing[3],
          }}
        >
          <Icon name="ChevronLeft" size={26} tone="accent" />
          <Text variant="nav" tone="accent">
            {backLabel}
          </Text>
        </Pressable>
      </View>
      <ScrollView
        contentContainerStyle={{
          paddingHorizontal: theme.spacing[4],
          paddingBottom: insets.bottom + theme.spacing[8],
          gap: theme.spacing[2],
        }}
        keyboardShouldPersistTaps="handled"
      >
        <Text variant="display" accessibilityRole="header">
          {title}
        </Text>
        {children}
      </ScrollView>
      {footer}
    </View>
  );
}

/** A rounded card of rows with an optional caption above and a note below. */
export function Group({
  title,
  note,
  children,
}: {
  readonly title?: string;
  readonly note?: string;
  readonly children: ReactNode;
}): React.ReactNode {
  const theme = useTheme();
  const rows = React.Children.toArray(children);
  return (
    <View style={{ marginTop: theme.spacing[3] }}>
      {title ? (
        <Text
          variant="label"
          tone="muted"
          style={{
            paddingHorizontal: theme.spacing[4],
            paddingBottom: theme.spacing[2],
          }}
        >
          {title}
        </Text>
      ) : null}
      <View
        style={{
          borderRadius: theme.radius.xl,
          overflow: "hidden",
          backgroundColor: theme.colors.panel,
        }}
      >
        {rows.map((row, index) => (
          <View key={index}>
            {index > 0 ? (
              <View
                style={{
                  height: theme.borderWidth.hairline,
                  marginLeft: theme.spacing[4],
                  backgroundColor: theme.colors.line,
                }}
              />
            ) : null}
            {row}
          </View>
        ))}
      </View>
      {note ? (
        <Text
          variant="metadata"
          tone="muted"
          style={{
            paddingHorizontal: theme.spacing[4],
            paddingTop: theme.spacing[2],
          }}
        >
          {note}
        </Text>
      ) : null}
    </View>
  );
}

export function Row({
  title,
  value,
  onPress,
  chevron = Boolean(onPress),
  tone = "default",
  centered = false,
  subtitle,
  trailing,
  disabled,
}: {
  readonly title: string;
  readonly value?: string;
  readonly subtitle?: string;
  readonly onPress?: () => void;
  readonly chevron?: boolean;
  readonly tone?: "default" | "danger";
  readonly centered?: boolean;
  readonly trailing?: ReactNode;
  readonly disabled?: boolean;
}): React.ReactNode {
  const theme = useTheme();
  return (
    <Pressable
      accessibilityRole={onPress ? "button" : undefined}
      accessibilityLabel={[title, subtitle, value].filter(Boolean).join(", ")}
      accessibilityState={{ disabled }}
      disabled={!onPress || disabled}
      onPress={onPress}
      style={({ pressed }) => ({
        minHeight: subtitle ? 64 : 52,
        flexDirection: "row",
        alignItems: "center",
        justifyContent: centered ? "center" : "flex-start",
        gap: theme.spacing[3],
        paddingHorizontal: theme.spacing[4],
        paddingVertical: theme.spacing[2],
        backgroundColor: pressed ? theme.colors.hover : "transparent",
        opacity: disabled ? 0.5 : 1,
      })}
    >
      <View style={{ flex: centered ? 0 : 1, gap: 2 }}>
        <Text variant="subheading" tone={tone} numberOfLines={1}>
          {title}
        </Text>
        {subtitle ? (
          <Text variant="metadata" tone="muted">
            {subtitle}
          </Text>
        ) : null}
      </View>
      {value ? (
        <Text variant="body" tone="muted">
          {value}
        </Text>
      ) : null}
      {/* A trailing pill keeps its width; the text column gives way, so every row is two lines. */}
      {trailing ? <View style={{ flexShrink: 0 }}>{trailing}</View> : null}
      {chevron && onPress && !centered ? (
        <Icon name="ChevronRight" size={18} tone="meta" />
      ) : null}
    </Pressable>
  );
}

/** The board's 51x31 toggle: a track that takes the accent when on and a round thumb. */
function Toggle({ on }: { readonly on: boolean }): React.ReactNode {
  const theme = useTheme();
  return (
    <View
      style={{
        width: 51,
        height: 31,
        borderRadius: 16,
        padding: 2,
        justifyContent: "center",
        alignItems: on ? "flex-end" : "flex-start",
        backgroundColor: on ? theme.colors.accent : theme.colors.disabled,
      }}
    >
      <View
        style={{
          width: 27,
          height: 27,
          borderRadius: 14,
          backgroundColor: on ? theme.colors.onAccent : theme.colors.raised,
        }}
      />
    </View>
  );
}

export function SwitchRow({
  title,
  value,
  onChange,
  disabled,
  accessibilityLabel,
}: {
  readonly title: string;
  readonly value: boolean;
  readonly onChange: (value: boolean) => void;
  readonly disabled?: boolean;
  readonly accessibilityLabel?: string;
}): React.ReactNode {
  const theme = useTheme();
  return (
    <Pressable
      accessibilityRole="switch"
      accessibilityLabel={accessibilityLabel ?? title}
      accessibilityState={{ checked: value, disabled }}
      disabled={disabled}
      onPress={() => onChange(!value)}
      style={({ pressed }) => ({
        minHeight: 52,
        flexDirection: "row",
        alignItems: "center",
        gap: theme.spacing[3],
        paddingHorizontal: theme.spacing[4],
        backgroundColor: pressed ? theme.colors.hover : "transparent",
        opacity: disabled ? 0.5 : 1,
      })}
    >
      <Text variant="subheading" style={{ flex: 1 }}>
        {title}
      </Text>
      <Toggle on={value} />
    </Pressable>
  );
}

import React, { type ReactNode } from "react";
import { Pressable, ScrollView, View } from "react-native";
import { useSafeAreaInsets } from "react-native-safe-area-context";
import { Icon, Text, useTheme } from "@notrelix/ui-mobile";

/** A settings page: a back link or title bar on top, grey canvas, cards of rows below. */
export function SettingsPage({
  title,
  large = false,
  back,
  done,
  children,
}: {
  readonly title: string;
  /** Large left-aligned title under a back link (Appearance); otherwise a centred bar title with "Xong". */
  readonly large?: boolean;
  readonly back?: { readonly label: string; readonly onPress: () => void };
  readonly done?: () => void;
  readonly children: ReactNode;
}): React.ReactNode {
  const theme = useTheme();
  const top = useSafeAreaInsets().top;
  return (
    <View
      style={{
        flex: 1,
        backgroundColor: theme.colors.sidebar,
        paddingTop: top,
      }}
    >
      {large ? (
        <View style={{ paddingHorizontal: theme.spacing[4] }}>
          {back ? (
            <Pressable
              accessibilityRole="button"
              accessibilityLabel={back.label}
              onPress={back.onPress}
              style={{
                minHeight: theme.sizes.touchTarget,
                flexDirection: "row",
                alignItems: "center",
                gap: theme.spacing[1],
              }}
            >
              <Icon name="ChevronLeft" size={20} tone="accent" />
              <Text variant="subheading" tone="accent">
                {back.label}
              </Text>
            </Pressable>
          ) : null}
          <Text variant="display" accessibilityRole="header">
            {title}
          </Text>
        </View>
      ) : (
        <View
          style={{
            minHeight: theme.sizes.touchTarget + 8,
            flexDirection: "row",
            alignItems: "center",
            paddingHorizontal: theme.spacing[4],
          }}
        >
          <View style={{ flex: 1 }} />
          <Text variant="subheading" accessibilityRole="header">
            {title}
          </Text>
          <View style={{ flex: 1, alignItems: "flex-end" }}>
            {done ? (
              <Pressable
                accessibilityRole="button"
                accessibilityLabel="Xong"
                onPress={done}
                style={{
                  minHeight: theme.sizes.touchTarget,
                  justifyContent: "center",
                }}
              >
                <Text variant="subheading" tone="accent">
                  Xong
                </Text>
              </Pressable>
            ) : null}
          </View>
        </View>
      )}
      <ScrollView
        contentContainerStyle={{
          padding: theme.spacing[4],
          gap: theme.spacing[4],
          paddingBottom: theme.spacing[10],
        }}
      >
        {children}
      </ScrollView>
    </View>
  );
}

export function SettingsGroup({
  title,
  children,
}: {
  readonly title?: string;
  readonly children: ReactNode;
}): React.ReactNode {
  const theme = useTheme();
  const rows = React.Children.toArray(children);
  return (
    <View style={{ gap: theme.spacing[2] }}>
      {title ? (
        <Text
          variant="label"
          tone="muted"
          accessibilityRole="header"
          style={{ paddingHorizontal: theme.spacing[2] }}
        >
          {title}
        </Text>
      ) : null}
      <View
        style={{
          // Raised and outlined: on the dark canvas the panel tone alone is nearly the page's own tone.
          backgroundColor: theme.colors.raised,
          borderColor: theme.colors.line,
          borderWidth: theme.borderWidth.hairline,
          borderRadius: theme.radius.xl,
          overflow: "hidden",
        }}
      >
        {rows.map((row, i) => (
          <View key={i}>
            {i > 0 ? (
              <View
                style={{
                  height: theme.borderWidth.hairline,
                  backgroundColor: theme.colors.line,
                  marginLeft: theme.spacing[4],
                }}
              />
            ) : null}
            {row}
          </View>
        ))}
      </View>
    </View>
  );
}

export function SettingsRow({
  title,
  value,
  leading,
  onPress,
  tone = "default",
  centered = false,
}: {
  readonly title: string;
  readonly value?: string;
  readonly leading?: ReactNode;
  readonly onPress?: () => void;
  readonly tone?: "default" | "danger";
  readonly centered?: boolean;
}): React.ReactNode {
  const theme = useTheme();
  return (
    <Pressable
      accessibilityRole={onPress ? "button" : undefined}
      accessibilityLabel={value ? `${title}, ${value}` : title}
      disabled={!onPress}
      onPress={onPress}
      style={({ pressed }) => ({
        minHeight: theme.sizes.touchTarget + 8,
        flexDirection: "row",
        alignItems: "center",
        justifyContent: centered ? "center" : "flex-start",
        gap: theme.spacing[3],
        paddingHorizontal: theme.spacing[4],
        backgroundColor: pressed ? theme.colors.hover : "transparent",
      })}
    >
      {leading}
      <Text
        variant="subheading"
        tone={tone === "danger" ? "danger" : "default"}
        style={centered ? undefined : { flex: 1 }}
      >
        {title}
      </Text>
      {value ? (
        <Text variant="body" tone="muted">
          {value}
        </Text>
      ) : null}
      {onPress && !centered ? (
        <Icon name="ChevronRight" size={18} tone="meta" />
      ) : null}
    </Pressable>
  );
}

/** An on/off row. Drawn here (track and thumb) so it renders the same in every theme and under test. */
export function ToggleRow({
  title,
  description,
  value,
  onChange,
  disabled = false,
}: {
  readonly title: string;
  readonly description?: string;
  readonly value: boolean;
  readonly onChange: (value: boolean) => void;
  readonly disabled?: boolean;
}): React.ReactNode {
  const theme = useTheme();
  return (
    <Pressable
      accessibilityRole="switch"
      accessibilityLabel={title}
      accessibilityHint={description}
      accessibilityState={{ checked: value, disabled }}
      disabled={disabled}
      onPress={() => onChange(!value)}
      style={{
        minHeight: theme.sizes.touchTarget + 12,
        flexDirection: "row",
        alignItems: "center",
        gap: theme.spacing[3],
        paddingHorizontal: theme.spacing[4],
        paddingVertical: theme.spacing[2],
        opacity: disabled ? 0.5 : 1,
      }}
    >
      <View style={{ flex: 1 }}>
        <Text variant="subheading">{title}</Text>
        {description ? (
          <Text variant="metadata" tone="muted">
            {description}
          </Text>
        ) : null}
      </View>
      <View
        style={{
          width: 51,
          height: 31,
          borderRadius: 16,
          padding: 2,
          backgroundColor: value
            ? theme.colors.accent
            : theme.colors.lineStrong,
          alignItems: value ? "flex-end" : "flex-start",
          justifyContent: "center",
        }}
      >
        <View
          style={{
            width: 27,
            height: 27,
            borderRadius: 14,
            backgroundColor: theme.colors.panel,
          }}
        />
      </View>
    </Pressable>
  );
}

import React from "react";
import { Pressable, View } from "react-native";
import type { IconName } from "../icons/icon-set";
import { useTheme } from "../theme/theme-provider";
import { Icon } from "./icon";
import { Text } from "./text";

export type BannerTone = "offline" | "info" | "warning" | "danger";

export interface BannerProps {
  readonly message: string;
  readonly tone?: BannerTone;
  readonly action?: { readonly label: string; readonly onPress: () => void };
}

const BANNER_ICON: Record<BannerTone, IconName> = {
  offline: "WifiOff",
  info: "Info",
  warning: "AlertTriangle",
  danger: "AlertCircle",
};

/** Inline status strip. `offline` is the "Mất kết nối" banner. */
export function Banner({
  message,
  tone = "info",
  action,
}: BannerProps): React.ReactNode {
  const theme = useTheme();
  const c = theme.colors;
  const colors = {
    offline: { bg: c.inverse, fg: c.onInverse },
    info: { bg: c.infoSoft, fg: c.onInfoSoft },
    warning: { bg: c.warningSoft, fg: c.onWarningSoft },
    danger: { bg: c.dangerSoft, fg: c.onDangerSoft },
  }[tone];
  return (
    <View
      accessibilityRole="alert"
      accessibilityLiveRegion="polite"
      style={{
        minHeight: theme.sizes.touchTarget,
        flexDirection: "row",
        alignItems: "center",
        gap: theme.spacing[2],
        paddingHorizontal: theme.spacing[4],
        paddingVertical: theme.spacing[2],
        backgroundColor: colors.bg,
      }}
    >
      <Icon name={BANNER_ICON[tone]} size={18} color={colors.fg} />
      <View style={{ flex: 1 }}>
        <Text variant="label" style={{ color: colors.fg }}>
          {message}
        </Text>
      </View>
      {action ? (
        <Pressable
          accessibilityRole="button"
          accessibilityLabel={action.label}
          onPress={action.onPress}
          hitSlop={8}
          style={{
            minHeight: theme.sizes.touchTarget,
            justifyContent: "center",
          }}
        >
          <Text
            variant="label"
            style={{ color: colors.fg, textDecorationLine: "underline" }}
          >
            {action.label}
          </Text>
        </Pressable>
      ) : null}
    </View>
  );
}

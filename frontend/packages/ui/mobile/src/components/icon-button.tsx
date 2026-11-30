import React from "react";
import type { IconName } from "../icons/icon-set";
import { useTheme } from "../theme/theme-provider";
import { Icon } from "./icon";
import { PressableScale } from "./pressable-scale";
import type { TextTone } from "./text";

export interface IconButtonProps {
  readonly icon: IconName;
  /** Required: an icon-only control has no other name. */
  readonly accessibilityLabel: string;
  readonly onPress?: () => void;
  readonly variant?: "ghost" | "subtle" | "accent";
  readonly disabled?: boolean;
  readonly tone?: TextTone;
  readonly testID?: string;
}

export function IconButton({
  icon,
  accessibilityLabel,
  onPress,
  variant = "ghost",
  disabled = false,
  tone,
  testID,
}: IconButtonProps): React.ReactNode {
  const theme = useTheme();
  const size = theme.sizes.touchTarget;
  const resting = {
    ghost: "transparent",
    subtle: theme.colors.subtle,
    accent: theme.colors.accent,
  }[variant];
  const iconTone: TextTone =
    tone ?? (variant === "accent" ? "onAccent" : "default");
  return (
    <PressableScale
      scaleTo={0.88}
      accessibilityRole="button"
      accessibilityLabel={accessibilityLabel}
      accessibilityState={{ disabled }}
      disabled={disabled}
      onPress={onPress}
      testID={testID}
      style={({ pressed }) => ({
        width: size,
        height: size,
        borderRadius: theme.radius.full,
        alignItems: "center",
        justifyContent: "center",
        backgroundColor: pressed ? theme.colors.hoverStrong : resting,
        opacity: disabled ? 0.5 : 1,
      })}
    >
      <Icon name={icon} size={22} tone={iconTone} />
    </PressableScale>
  );
}

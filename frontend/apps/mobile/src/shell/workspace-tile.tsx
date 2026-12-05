import React from "react";
import { View } from "react-native";
import { Badge, Text, useTheme, type Theme } from "@notrelix/ui-mobile";
import {
  workspaceInitials,
  workspaceTone,
  type WorkspaceTone,
} from "./workspace-model";

export function toneColors(
  theme: Theme,
  tone: WorkspaceTone,
): { bg: string; fg: string } {
  const c = theme.colors;
  return {
    accent: { bg: c.accentSoft, fg: c.onAccentSoft },
    warning: { bg: c.warningSoft, fg: c.onWarningSoft },
    success: { bg: c.successSoft, fg: c.onSuccessSoft },
    info: { bg: c.infoSoft, fg: c.onInfoSoft },
  }[tone];
}

export interface WorkspaceTileProps {
  readonly id: string;
  readonly name: string;
  readonly size?: number;
  readonly selected?: boolean;
  /** A count in a round badge on the corner. */
  readonly badge?: number;
  /** A red dot on the corner (something new, no count). */
  readonly dot?: boolean;
}

/** The workspace's initials on its own tone, with an optional unread badge or dot. */
export function WorkspaceTile({
  id,
  name,
  size = 44,
  selected = false,
  badge = 0,
  dot = false,
}: WorkspaceTileProps): React.ReactNode {
  const theme = useTheme();
  const { bg, fg } = toneColors(theme, workspaceTone(id));
  return (
    <View style={{ width: size, height: size }}>
      <View
        style={{
          width: size,
          height: size,
          borderRadius: Math.round(size * 0.28),
          backgroundColor: bg,
          alignItems: "center",
          justifyContent: "center",
          borderWidth: selected ? 2 : 0,
          borderColor: theme.colors.accent,
        }}
      >
        <Text
          variant="label"
          style={{
            color: fg,
            fontSize: Math.round(size * 0.36),
            lineHeight: Math.round(size * 0.46),
          }}
          maxFontSizeMultiplier={1.2}
        >
          {workspaceInitials(name)}
        </Text>
      </View>
      {badge > 0 ? (
        <View style={{ position: "absolute", top: -6, right: -8 }}>
          <Badge count={badge} tone="danger" />
        </View>
      ) : dot ? (
        <View
          style={{
            position: "absolute",
            top: -2,
            right: -2,
            width: 12,
            height: 12,
            borderRadius: 6,
            backgroundColor: theme.colors.danger,
            borderWidth: 2,
            borderColor: theme.colors.canvas,
          }}
        />
      ) : null}
    </View>
  );
}

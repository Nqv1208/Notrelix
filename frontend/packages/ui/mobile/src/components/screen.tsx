import React, { type ReactNode } from "react";
import { View, type StyleProp, type ViewStyle } from "react-native";
import { useTheme } from "../theme/theme-provider";

export interface ScreenProps {
  readonly children: ReactNode;
  /** Page gutter around the content (default on). */
  readonly padded?: boolean;
  readonly style?: StyleProp<ViewStyle>;
}

/** Full-height page on the theme's canvas colour. */
export function Screen({
  children,
  padded = true,
  style,
}: ScreenProps): React.ReactNode {
  const theme = useTheme();
  return (
    <View
      style={[
        {
          flex: 1,
          backgroundColor: theme.colors.canvas,
          padding: padded ? theme.spacing[4] : 0,
        },
        style,
      ]}
    >
      {children}
    </View>
  );
}

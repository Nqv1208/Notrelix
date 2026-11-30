import React from "react";
import { View } from "react-native";
import {
  IndeterminateBar,
  NotrelixLoader,
  Text,
  fontFamilyFor,
  useTheme,
} from "@notrelix/ui-mobile";

/** Full-screen loader while the session restores: the mark's strokes pulse in turn over a thin progress bar. */
export function LoadingScreen({
  label,
}: {
  readonly label: string;
}): React.ReactNode {
  const theme = useTheme();
  return (
    <View
      accessibilityViewIsModal
      style={{
        flex: 1,
        alignItems: "center",
        justifyContent: "center",
        backgroundColor: theme.colors.panel,
        paddingHorizontal: theme.spacing[6],
      }}
    >
      <NotrelixLoader width={98} />
      <Text
        variant="subheading"
        accessibilityRole="header"
        style={{
          marginTop: 28,
          fontSize: 17,
          lineHeight: 24,
          fontFamily: fontFamilyFor("sans", "600"),
        }}
      >
        {label}
      </Text>
      <View style={{ marginTop: 18 }}>
        <IndeterminateBar width={120} />
      </View>
    </View>
  );
}

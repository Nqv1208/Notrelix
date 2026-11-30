import React from "react";
import { View } from "react-native";
import { Text, useTheme } from "@notrelix/ui-mobile";

/** Monochrome mark for Google, in theme colours (the glyph is a letter, not a trademark asset). */
export function GoogleMark(): React.ReactNode {
  const theme = useTheme();
  return (
    <View
      accessibilityElementsHidden
      importantForAccessibility="no-hide-descendants"
      style={{
        width: 20,
        height: 20,
        borderRadius: 10,
        borderWidth: 2,
        borderColor: theme.colors.text,
        alignItems: "center",
        justifyContent: "center",
      }}
    >
      <Text variant="metadata" style={{ fontWeight: "700", lineHeight: 12 }}>
        G
      </Text>
    </View>
  );
}

/** Four squares in the identity tones, the Microsoft layout. */
export function MicrosoftMark(): React.ReactNode {
  const theme = useTheme();
  const { blue, coral, sage, gold } = theme.colors.identity;
  const square = (color: string) => (
    <View style={{ width: 9, height: 9, backgroundColor: color }} />
  );
  return (
    <View
      accessibilityElementsHidden
      importantForAccessibility="no-hide-descendants"
      style={{
        width: 20,
        height: 20,
        flexDirection: "row",
        flexWrap: "wrap",
        gap: 2,
      }}
    >
      {square(coral.fill)}
      {square(sage.fill)}
      {square(blue.fill)}
      {square(gold.fill)}
    </View>
  );
}

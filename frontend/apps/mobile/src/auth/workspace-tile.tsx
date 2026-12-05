import React from "react";
import { View } from "react-native";
import {
  Text,
  fontFamilyFor,
  identityOf,
  initialsOf,
  useTheme,
} from "@notrelix/ui-mobile";

/** The rounded-square mark of a workspace in the picker: its initials on a stable identity tone. */
export function WorkspaceTile({
  name,
  size = 44,
}: {
  name: string;
  size?: number;
}): React.ReactNode {
  const theme = useTheme();
  const tone = theme.colors.identity[identityOf(name)];
  return (
    <View
      accessibilityElementsHidden
      importantForAccessibility="no-hide-descendants"
      style={{
        width: size,
        height: size,
        borderRadius: 12,
        alignItems: "center",
        justifyContent: "center",
        backgroundColor: tone.fill,
      }}
    >
      <Text
        variant="label"
        maxFontSizeMultiplier={1}
        style={{
          color: tone.onFill,
          fontFamily: fontFamilyFor("sans", "700"),
          fontSize: 16,
        }}
      >
        {initialsOf(name)}
      </Text>
    </View>
  );
}

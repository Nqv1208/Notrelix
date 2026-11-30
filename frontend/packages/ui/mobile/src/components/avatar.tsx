import React from "react";
import { Image, View } from "react-native";
import { IDENTITY_IDS } from "@notrelix/ui-tokens";
import { useTheme } from "../theme/theme-provider";
import { Text } from "./text";

export interface AvatarProps {
  readonly name: string;
  readonly imageUri?: string | null;
  readonly size?: 24 | 32 | 40 | 56;
}

/** Up to two initials: first and last word of the name. */
export function initialsOf(name: string): string {
  const words = name.trim().split(/\s+/).filter(Boolean);
  if (words.length === 0) return "?";
  const first = words[0]!;
  const last = words.length > 1 ? words[words.length - 1]! : "";
  // "Workspace 10" reads "W10", not "W1": a trailing number stays whole.
  if (/^\d{1,2}$/.test(last)) return `${first.charAt(0)}${last}`.toUpperCase();
  return `${first.charAt(0)}${last.charAt(0)}`.toUpperCase();
}

/** Stable identity colour per name so one person always looks the same. */
export function identityOf(name: string): (typeof IDENTITY_IDS)[number] {
  let hash = 0;
  for (const char of name) hash = (hash * 31 + char.charCodeAt(0)) >>> 0;
  return IDENTITY_IDS[hash % IDENTITY_IDS.length]!;
}

export function Avatar({
  name,
  imageUri,
  size = 32,
}: AvatarProps): React.ReactNode {
  const theme = useTheme();
  const tone = theme.colors.identity[identityOf(name)];
  const shape = { width: size, height: size, borderRadius: size / 2 };
  return (
    <View
      accessible
      accessibilityRole="image"
      accessibilityLabel={name}
      style={[
        shape,
        {
          alignItems: "center",
          justifyContent: "center",
          overflow: "hidden",
          backgroundColor: tone.fill,
        },
      ]}
    >
      {imageUri ? (
        <Image
          source={{ uri: imageUri }}
          style={shape}
          accessibilityIgnoresInvertColors
        />
      ) : (
        <Text
          variant={size >= 40 ? "label" : "avatar-lg"}
          style={{ color: tone.onFill }}
          maxFontSizeMultiplier={1}
        >
          {initialsOf(name)}
        </Text>
      )}
    </View>
  );
}

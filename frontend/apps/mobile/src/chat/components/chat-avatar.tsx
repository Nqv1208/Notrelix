import React from "react";
import { View } from "react-native";
import {
  Icon,
  Text,
  identityOf,
  initialsOf,
  useTheme,
} from "@notrelix/ui-mobile";

export interface ChatAvatarProps {
  readonly name: string;
  readonly size: number;
  /** A channel: a rounded tile with "#" instead of initials. */
  readonly tile?: boolean;
}

/** One person (or channel) always has the same identity colour. */
export function ChatAvatar({
  name,
  size,
  tile = false,
}: ChatAvatarProps): React.ReactNode {
  const theme = useTheme();
  const tone = theme.colors.identity[identityOf(name)];
  return (
    <View
      accessible
      accessibilityRole="image"
      accessibilityLabel={tile ? `#${name}` : name}
      style={{
        width: size,
        height: size,
        borderRadius: tile ? theme.radius.xl : size / 2,
        alignItems: "center",
        justifyContent: "center",
        backgroundColor: tone.fill,
      }}
    >
      {tile ? (
        <Icon name="Hash" size={Math.round(size * 0.46)} color={tone.onFill} />
      ) : (
        <Text
          variant="label"
          maxFontSizeMultiplier={1}
          style={{ color: tone.onFill, fontSize: Math.round(size * 0.38) }}
        >
          {initialsOf(name)}
        </Text>
      )}
    </View>
  );
}
